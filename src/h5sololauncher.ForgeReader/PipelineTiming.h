#pragma once
#include "RuntimeSupport.h"
#include "PipelineStore.h"
#include <d3d12.h>
#include <deque>
#include <tuple>
#include <unordered_map>

// Forge's graphics pipelines (PSO), through ID3D12Device::CreateGraphicsPipelineState (shared D3D12Core vtable slot 10).
// Options from the launcher (CampaignDeformation request):
//  2 = timing (stage 1): QPC per creation, repeats by session key; summary in the status message, events in diag\pso.csv.
//  4 = learning: copy each new descriptor to LocalState\h5sololauncher\graphics\learned.h5pso (saved every minute).
//  8 = "Precompilar graficos": when Forge first creates a learned pipeline with a root signature, 1-3 helper threads
//      create every other learned pipeline of that root signature (through an ID3D12PipelineLibrary saved next to the
//      learned file, falling back to plain creation) and later requests with the same descriptor get that object.
// Without 8 Forge always gets its own call with its own arguments.
namespace h5runtime::pipelines {
using CreateCall=HRESULT(STDMETHODCALLTYPE*)(ID3D12Device*,const D3D12_GRAPHICS_PIPELINE_STATE_DESC*,REFIID,void**);
constexpr uint32_t optionTiming=2,optionLearn=4,optionPrecompile=8;
struct Exclusive{SRWLOCK& l;explicit Exclusive(SRWLOCK& x):l(x){AcquireSRWLockExclusive(&l);}~Exclusive(){ReleaseSRWLockExclusive(&l);}Exclusive(const Exclusive&)=delete;Exclusive& operator=(const Exclusive&)=delete;};
struct Shared{SRWLOCK& l;explicit Shared(SRWLOCK& x):l(x){AcquireSRWLockShared(&l);}~Shared(){ReleaseSRWLockShared(&l);}Shared(const Shared&)=delete;Shared& operator=(const Shared&)=delete;};

inline uint32_t mode=0;
inline CreateCall original=nullptr;
inline void** slot=nullptr;
inline ID3D12Device* device=nullptr;
inline SRWLOCK lock=SRWLOCK_INIT;
// Timing
inline std::unordered_map<uint64_t,uint32_t> created;   // session key -> creations
inline volatile LONG calls=0,repeats=0,over16=0,over50=0,over100=0,failures=0,withBlob=0;
inline volatile LONG64 totalTicks=0,maxTicks=0;
inline LARGE_INTEGER frequency{};
struct Event{uint64_t at,key;uint32_t micros,thread,count;};
inline Event recent[4096]{};
inline volatile LONG written=0;
// Learning and precompiling
inline pipelineStore::Store store;
inline std::wstring folder;                                         // ...\LocalState\h5sololauncher\graphics
inline std::unordered_map<void*,uint32_t> rootOrdinal;               // live root signature -> learned ordinal
inline std::unordered_map<uint32_t,ID3D12RootSignature*> rootObject; // mapped ordinals (kept alive)
inline std::deque<uint32_t> pending;
inline std::unordered_map<uint64_t,ID3D12PipelineState*> ready;      // session key -> precreated pipeline
inline volatile LONG storeDirty=0,learnedNew=0,reused=0,precreated=0,precreateFailed=0,libraryHits=0,libraryDirty=0;
inline const char* storeState="off";
inline HANDLE wake=nullptr;
inline CONDITION_VARIABLE work=CONDITION_VARIABLE_INIT;              // wakes the precreation helper threads
inline ID3D12PipelineLibrary* library=nullptr;
inline std::vector<unsigned char> libraryBlob;                       // must outlive the library
inline SRWLOCK libraryLock=SRWLOCK_INIT;
inline const char* libraryState="off";
inline std::deque<std::pair<uint64_t,ID3D12PipelineState*>> toStore; // Forge's own compiles waiting to enter the library
inline volatile LONG libraryServed=0,libraryStored=0;
// Root signatures: ID3D12Device::CreateRootSignature (vtable slot 16) is watched so each learned root signature keeps its
// serialized blob. A later session recreates them at install (Forge still at the main menu) and compiles every learned
// pipeline into the library before the mission needs it ("warm"). Those helper-owned objects never reach Forge: Forge
// gets the library copy, loaded with its own root signature.
using RootCall=HRESULT(STDMETHODCALLTYPE*)(ID3D12Device*,UINT,const void*,SIZE_T,REFIID,void**);
inline RootCall rootOriginal=nullptr;
inline void** rootSlot=nullptr;
inline std::unordered_map<void*,std::vector<unsigned char>> rootBlobs;   // this session: Forge's root object -> blob
inline std::unordered_map<void*,bool> ownRoots;                          // root signatures the helpers created
inline volatile LONG warmQueued=0,warmed=0;
inline void libraryName(uint64_t content,wchar_t (&name)[24]){swprintf_s(name,L"%016llx",static_cast<unsigned long long>(content));}
// Render thread: never waits. If a helper holds the library (storing or saving), the caller compiles as before.
inline HRESULT loadFromLibrary(uint64_t content,const D3D12_GRAPHICS_PIPELINE_STATE_DESC* desc,ID3D12PipelineState** out){
    *out=nullptr;if(!TryAcquireSRWLockExclusive(&libraryLock))return E_PENDING;
    wchar_t name[24];libraryName(content,name);HRESULT hr=E_FAIL;
    __try{hr=library->LoadGraphicsPipeline(name,desc,__uuidof(ID3D12PipelineState),reinterpret_cast<void**>(out));}__except(EXCEPTION_EXECUTE_HANDLER){hr=E_FAIL;*out=nullptr;}
    ReleaseSRWLockExclusive(&libraryLock);return hr;
}
// Render thread: only takes a reference and queues; StorePipeline runs on a helper thread.
inline void queueStore(uint64_t content,IUnknown* object){
    ID3D12PipelineState* made=nullptr;if(FAILED(object->QueryInterface(IID_PPV_ARGS(&made))) || !made)return;
    bool queued=false;try{Exclusive guard(lock);if(toStore.size()<4096){toStore.emplace_back(content,made);queued=true;}}catch(...){}
    if(queued)WakeAllConditionVariable(&work);else made->Release();
}

inline void learn(const D3D12_GRAPHICS_PIPELINE_STATE_DESC& d,uint64_t content){
    try{
        Exclusive guard(lock);
        void* root=d.pRootSignature;uint32_t ordinal=0;
        auto found=rootOrdinal.find(root);
        if(found!=rootOrdinal.end())ordinal=found->second;
        else{
            // A root signature seen for the first time: if this pipeline was learned before, its ordinal names it
            // (also when the helpers already recreated that ordinal for warming: Forge's own object replaces theirs).
            auto learned=store.byKey.find(content);bool known=false,warming=false;uint32_t candidate=0;
            if(learned!=store.byKey.end()){candidate=store.records[learned->second].root;auto mapped=rootObject.find(candidate);
                warming=mapped!=rootObject.end() && ownRoots.count(mapped->second);known=mapped==rootObject.end() || warming;}
            ordinal=known?candidate:store.nextRoot++;
            rootOrdinal[root]=ordinal;if(d.pRootSignature)d.pRootSignature->AddRef();rootObject[ordinal]=d.pRootSignature;
            if(known && !warming && (mode&optionPrecompile) && wake){pending.push_back(ordinal);SetEvent(wake);WakeAllConditionVariable(&work);}
            auto blob=rootBlobs.find(root);
            if(blob!=rootBlobs.end() && (mode&optionLearn) && !store.roots.count(ordinal) && store.roots.size()<pipelineStore::maxRoots){
                store.roots.emplace(ordinal,blob->second);InterlockedExchange(&storeDirty,1);}
        }
        if((mode&optionLearn) && pipelineStore::add(store,d,content,ordinal)){InterlockedExchange(&storeDirty,1);InterlockedIncrement(&learnedNew);}
    }catch(...){}
}
inline void keepRootBlob(IUnknown* object,const void* blob,SIZE_T size){
    ID3D12RootSignature* root=nullptr;if(FAILED(object->QueryInterface(IID_PPV_ARGS(&root))) || !root)return;
    try{Exclusive guard(lock);if(!rootBlobs.count(root) && rootBlobs.size()<pipelineStore::maxRoots){auto p=static_cast<const unsigned char*>(blob);rootBlobs.emplace(root,std::vector<unsigned char>(p,p+size));}}catch(...){}
    root->Release(); // the key is only compared with descriptors; Forge keeps its own reference
}
inline HRESULT STDMETHODCALLTYPE createRoot(ID3D12Device* caller,UINT node,const void* blob,SIZE_T size,REFIID riid,void** out){
    auto result=rootOriginal(caller,node,blob,size,riid,out);
    if(SUCCEEDED(result) && out && *out && blob && size>0 && size<=pipelineStore::maxRootSize)keepRootBlob(static_cast<IUnknown*>(*out),blob,size);
    return result;
}
inline HRESULT STDMETHODCALLTYPE create(ID3D12Device* caller,const D3D12_GRAPHICS_PIPELINE_STATE_DESC* desc,REFIID riid,void** state){
    LARGE_INTEGER start{},end{};QueryPerformanceCounter(&start);
    uint64_t content=0,session=0;
    __try{if(desc){content=pipelineStore::contentKey(*desc);session=pipelineStore::sessionKey(*desc,content);}}__except(EXCEPTION_EXECUTE_HANDLER){content=session=0;}
    HRESULT result=E_FAIL;bool served=false,fromLibrary=false;
    if(session && state && (mode&optionPrecompile)){
        ID3D12PipelineState* hit=nullptr;AcquireSRWLockShared(&lock);auto it=ready.find(session);if(it!=ready.end()){hit=it->second;hit->AddRef();}ReleaseSRWLockShared(&lock);
        if(hit){result=hit->QueryInterface(riid,state);hit->Release();served=SUCCEEDED(result);if(served)InterlockedIncrement(&reused);}
        // Not precreated yet: any pipeline compiled in an earlier session is in the library under its content key and
        // loads in about a millisecond instead of a 50-200 ms driver compile. Never wait for the library here: if a
        // helper holds it (storing or saving), compile as before.
        if(!served && library){
            ID3D12PipelineState* loaded=nullptr;
            if(SUCCEEDED(loadFromLibrary(content,desc,&loaded)) && loaded){result=loaded->QueryInterface(riid,state);loaded->Release();served=fromLibrary=SUCCEEDED(result);if(served)InterlockedIncrement(&libraryServed);}
        }
    }
    if(!served){
        result=original(caller,desc,riid,state);
        // Keep Forge's own compile for the next session: a helper thread copies it into the library.
        if(SUCCEEDED(result) && content && state && *state && library && (mode&optionPrecompile))queueStore(content,static_cast<IUnknown*>(*state));
    }
    QueryPerformanceCounter(&end);
    auto ticks=end.QuadPart-start.QuadPart;uint32_t count=0;
    auto micros=static_cast<uint32_t>(ticks*1000000/(frequency.QuadPart?frequency.QuadPart:1));
    AcquireSRWLockExclusive(&lock);
    if(session){count=++created[session];if(count>1)InterlockedIncrement(&repeats);}
    recent[static_cast<uint32_t>(calls)%4096]={static_cast<uint64_t>(end.QuadPart),session,micros,GetCurrentThreadId(),count};
    ReleaseSRWLockExclusive(&lock);
    InterlockedIncrement(&calls);InterlockedAdd64(&totalTicks,ticks);
    for(auto previous=maxTicks;ticks>previous;previous=maxTicks)if(InterlockedCompareExchange64(&maxTicks,ticks,previous)==previous)break;
    if(micros>16000)InterlockedIncrement(&over16);if(micros>50000)InterlockedIncrement(&over50);if(micros>100000)InterlockedIncrement(&over100);
    if(FAILED(result))InterlockedIncrement(&failures);
    if(desc && desc->CachedPSO.CachedBlobSizeInBytes)InterlockedIncrement(&withBlob); // Forge's own PSO cache in use
    // A library load still maps its root signature, so the rest of that root signature is precreated.
    if(content && (!served || fromLibrary) && SUCCEEDED(result) && (mode&(optionLearn|optionPrecompile)))learn(*desc,content);
    return result;
}
// Precreation work: one job per learned pipeline of a mapped root signature. Several helper threads (never Forge's)
// take jobs, so a root signature with hundreds of pipelines is not compiled one by one while Forge waits for them.
inline std::deque<std::pair<size_t,uint32_t>> jobs;                  // learned record index, root ordinal
inline std::unordered_map<uint64_t,bool> inflight;                   // session keys a helper thread is creating
inline volatile LONG skippedCreated=0;
inline LONG workers=0;
// Under the exclusive lock: turns mapped root signatures into jobs, in learned order (roughly the order of play).
inline void expandPending(){
    while(!pending.empty()){auto ordinal=pending.front();pending.pop_front();
        for(size_t i=0;i<store.records.size();i++)if(store.records[i].root==ordinal)jobs.emplace_back(i,ordinal);}
}
// Warming with a helper-owned root signature: make sure the library holds this pipeline, then let the object go
// (Forge never receives it; it loads the library copy with its own root signature).
inline void warmOne(uint64_t content,const D3D12_GRAPHICS_PIPELINE_STATE_DESC& desc){
    wchar_t name[24];libraryName(content,name);ID3D12PipelineState* pso=nullptr;HRESULT hr=E_FAIL;
    if(library){Exclusive guard(libraryLock);hr=library->LoadGraphicsPipeline(name,&desc,IID_PPV_ARGS(&pso));}
    if(SUCCEEDED(hr) && pso){pso->Release();InterlockedIncrement(&warmed);return;}
    pso=nullptr;hr=original(device,&desc,IID_PPV_ARGS(&pso)); // without a library this still fills the driver's own shader cache
    if(FAILED(hr) || !pso){InterlockedIncrement(&precreateFailed);return;}
    if(library){Exclusive guard(libraryLock);if(SUCCEEDED(library->StorePipeline(name,pso))){InterlockedExchange(&libraryDirty,1);InterlockedIncrement(&libraryStored);}}
    pso->Release();InterlockedIncrement(&warmed);
}
// At install, before the mission: recreate every learned root signature that has a saved blob and queue all of their
// pipelines in learned order. Under the exclusive lock; device calls are cheap here (no shader compiles).
inline void queueWarm(){
    if(!rootOriginal || !device)return;
    std::unordered_map<uint32_t,bool> mapped;
    for(const auto& [ordinal,blob]:store.roots){
        if(rootObject.count(ordinal))continue;
        ID3D12RootSignature* made=nullptr;
        if(FAILED(rootOriginal(device,0,blob.data(),blob.size(),IID_PPV_ARGS(&made))) || !made)continue;
        if(rootOrdinal.count(made)){made->Release();continue;} // the runtime returned one Forge already uses: nothing to warm
        rootObject[ordinal]=made;rootOrdinal[made]=ordinal;ownRoots.emplace(made,true);mapped.emplace(ordinal,true);
    }
    for(size_t i=0;i<store.records.size();i++)if(mapped.count(store.records[i].root)){jobs.emplace_back(i,store.records[i].root);InterlockedIncrement(&warmQueued);}
    if(!mapped.empty())WakeAllConditionVariable(&work);
}
// Creates one learned pipeline, unless it is ready, being created, or Forge already created it this session
// (then the driver already has it and repeats cost nothing: skip it and keep the helpers for pipelines still ahead).
inline void precreateOne(size_t index,uint32_t ordinal){
    uint64_t key=0;bool claimed=false;
    try{
        pipelineStore::Record record;pipelineStore::Built built;ID3D12RootSignature* root=nullptr;bool own=false;
        {Shared guard(lock);auto r=rootObject.find(ordinal);if(r==rootObject.end() || index>=store.records.size())return;root=r->second;own=ownRoots.count(root)>0;
            record=store.records[index];if(!pipelineStore::build(store,record,root,built))return;key=pipelineStore::sessionKey(built.desc,record.key);}
        if(own){warmOne(record.key,built.desc);return;}
        {Exclusive guard(lock);if(ready.count(key) || inflight.count(key))return;
            if(created.count(key)){InterlockedIncrement(&skippedCreated);return;}
            inflight.emplace(key,true);claimed=true;}
        wchar_t name[24];swprintf_s(name,L"%016llx",static_cast<unsigned long long>(record.key));
        ID3D12PipelineState* pso=nullptr;HRESULT hr=E_FAIL;
        if(library){Exclusive guard(libraryLock);hr=library->LoadGraphicsPipeline(name,&built.desc,IID_PPV_ARGS(&pso));}
        if(SUCCEEDED(hr) && pso)InterlockedIncrement(&libraryHits);
        else{pso=nullptr;hr=original(device,&built.desc,IID_PPV_ARGS(&pso));
            if(SUCCEEDED(hr) && pso && library){Exclusive guard(libraryLock);if(SUCCEEDED(library->StorePipeline(name,pso)))InterlockedExchange(&libraryDirty,1);}}
        Exclusive guard(lock);inflight.erase(key);claimed=false;
        if(FAILED(hr) || !pso){InterlockedIncrement(&precreateFailed);return;}
        if(ready.emplace(key,pso).second)InterlockedIncrement(&precreated);else pso->Release();
    }catch(...){
        InterlockedIncrement(&precreateFailed);
        if(claimed){try{Exclusive guard(lock);inflight.erase(key);}catch(...){}}
    }
}
// Copies one of Forge's own compiled pipelines into the library (helper thread). A name already stored is refused.
inline void storeOne(uint64_t content,ID3D12PipelineState* pso){
    if(library){wchar_t name[24];libraryName(content,name);Exclusive guard(libraryLock);
        if(SUCCEEDED(library->StorePipeline(name,pso))){InterlockedExchange(&libraryDirty,1);InterlockedIncrement(&libraryStored);}}
    pso->Release();
}
// Under the exclusive lock: the next piece of work, stores first (they free Forge's objects sooner).
inline bool takeWork(std::pair<uint64_t,ID3D12PipelineState*>& keep,size_t& index,uint32_t& ordinal){
    if(!toStore.empty()){keep=toStore.front();toStore.pop_front();return true;}
    expandPending();if(jobs.empty())return false;
    keep={0,nullptr};std::tie(index,ordinal)=jobs.front();jobs.pop_front();return true;
}
inline void runWork(const std::pair<uint64_t,ID3D12PipelineState*>& keep,size_t index,uint32_t ordinal){
    if(keep.second)storeOne(keep.first,keep.second);else precreateOne(index,ordinal);
}
// Runs every queued job on the calling thread (tests, and a helper thread draining after a wake).
inline void drain(){
    for(;;){std::pair<uint64_t,ID3D12PipelineState*> keep{0,nullptr};size_t index=0;uint32_t ordinal=0;
        {Exclusive guard(lock);if(!takeWork(keep,index,ordinal))return;}
        runWork(keep,index,ordinal);}
}
// Kept for callers that precreate one root signature directly.
inline void precreate(uint32_t ordinal){{Exclusive guard(lock);pending.push_back(ordinal);}drain();}
inline DWORD WINAPI worker(void*){
    SetThreadPriority(GetCurrentThread(),THREAD_PRIORITY_BELOW_NORMAL); // Forge's render thread wins any contention
    for(;;){std::pair<uint64_t,ID3D12PipelineState*> keep{0,nullptr};size_t index=0;uint32_t ordinal=0;
        {Exclusive guard(lock);while(!takeWork(keep,index,ordinal))SleepConditionVariableSRW(&work,&lock,INFINITE,0);}
        runWork(keep,index,ordinal);}
}
// A quarter of the logical processors, 1 to 3: 3 on a 6-core/12-thread CPU, leaving the rest to Forge.
inline LONG workerCount(){SYSTEM_INFO info{};GetSystemInfo(&info);LONG n=static_cast<LONG>(info.dwNumberOfProcessors)/4;return n<1?1:(n>3?3:n);}

inline std::vector<unsigned char> readAll(const std::wstring& path){
    std::vector<unsigned char> data;auto file=CreateFileW(path.c_str(),GENERIC_READ,FILE_SHARE_READ,nullptr,OPEN_EXISTING,FILE_ATTRIBUTE_NORMAL,nullptr);if(file==INVALID_HANDLE_VALUE)return data;
    LARGE_INTEGER size{};if(GetFileSizeEx(file,&size) && size.QuadPart>0 && size.QuadPart<(1ll<<30)){data.resize(static_cast<size_t>(size.QuadPart));DWORD read=0;if(!ReadFile(file,data.data(),static_cast<DWORD>(data.size()),&read,nullptr) || read!=data.size())data.clear();}
    CloseHandle(file);return data;
}
// Writes next to the target and swaps it in, so a crash never leaves half a file.
inline bool writeAll(const std::wstring& path,const std::vector<unsigned char>& data){
    auto temp=path+L".tmp";auto file=CreateFileW(temp.c_str(),GENERIC_WRITE,0,nullptr,CREATE_ALWAYS,FILE_ATTRIBUTE_NORMAL,nullptr);if(file==INVALID_HANDLE_VALUE)return false;
    DWORD out=0;auto ok=WriteFile(file,data.data(),static_cast<DWORD>(data.size()),&out,nullptr) && out==data.size() && FlushFileBuffers(file);CloseHandle(file);
    return ok && MoveFileExW(temp.c_str(),path.c_str(),MOVEFILE_REPLACE_EXISTING|MOVEFILE_WRITE_THROUGH);
}
inline void persist(){
    if(folder.empty())return;
    if(InterlockedExchange(&storeDirty,0)){std::vector<unsigned char> bytes;try{Shared guard(lock);bytes=pipelineStore::save(store);}catch(...){}if(!bytes.empty())writeAll(folder+L"\\learned.h5pso",bytes);}
    if(library && InterlockedExchange(&libraryDirty,0)){std::vector<unsigned char> bytes;
        try{Exclusive guard(libraryLock);bytes.resize(library->GetSerializedSize());if(FAILED(library->Serialize(bytes.data(),bytes.size())))bytes.clear();}catch(...){bytes.clear();}
        if(!bytes.empty())writeAll(folder+L"\\library.bin",bytes);}
}
// The driver rejects a library from another driver or GPU, or a damaged one: start an empty library then.
inline ID3D12PipelineLibrary* openLibrary(ID3D12Device* target,std::vector<unsigned char>& blob,const char*& state){
    ID3D12Device1* device1=nullptr;if(FAILED(target->QueryInterface(IID_PPV_ARGS(&device1))) || !device1){state="unsupported";return nullptr;}
    ID3D12PipelineLibrary* result=nullptr;bool rejected=false;
    if(!blob.empty()){if(SUCCEEDED(device1->CreatePipelineLibrary(blob.data(),blob.size(),IID_PPV_ARGS(&result))) && result)state="loaded";else{result=nullptr;blob.clear();rejected=true;}}
    if(!result){if(SUCCEEDED(device1->CreatePipelineLibrary(nullptr,0,IID_PPV_ARGS(&result))) && result)state=rejected?"reset":"new";else{result=nullptr;state="unsupported";}}
    device1->Release();return result;
}
// Saves what changed once a minute. Precreation runs on the worker threads, so mapping a new root signature no
// longer triggers a 40 MB write in the middle of play.
inline DWORD WINAPI background(void*){for(;;){Sleep(60000);persist();}}

// D3D12 keeps one device per adapter and process, so this returns Forge's own device; every device shares the
// D3D12Core vtable, whose slot 10 is CreateGraphicsPipelineState.
inline void install(uint32_t options,const std::wstring& graphics){
    if(original)return; // already installed in this Forge process (the helper stays loaded between arms)
    mode=options;QueryPerformanceFrequency(&frequency);
    using Create=HRESULT(WINAPI*)(IUnknown*,D3D_FEATURE_LEVEL,REFIID,void**);
    auto make=reinterpret_cast<Create>(GetProcAddress(GetModuleHandleW(L"d3d12.dll"),"D3D12CreateDevice"));require(make!=nullptr,"Forge's D3D12 runtime is unavailable.");
    ID3D12Device* found=nullptr;require(SUCCEEDED(make(nullptr,D3D_FEATURE_LEVEL_11_0,__uuidof(ID3D12Device),reinterpret_cast<void**>(&found))) && found,"Forge's D3D12 device is unavailable.");
    device=found; // kept for precreation
    if((mode&(optionLearn|optionPrecompile)) && !graphics.empty()){
        folder=graphics;CreateDirectoryW(folder.c_str(),nullptr);
        auto bytes=readAll(folder+L"\\learned.h5pso");storeState=bytes.empty()?"new":pipelineStore::load(bytes.data(),bytes.size(),store)?"loaded":"discarded";
        if(mode&optionPrecompile){libraryBlob=readAll(folder+L"\\library.bin");library=openLibrary(device,libraryBlob,libraryState);}
        wake=CreateEventW(nullptr,FALSE,FALSE,nullptr);require(wake!=nullptr,"Could not prepare graphics precompilation.");
        auto thread=CreateThread(nullptr,0,background,nullptr,0,nullptr);require(thread!=nullptr,"Could not prepare graphics precompilation.");CloseHandle(thread);
        if(mode&optionPrecompile)for(LONG i=0,n=workerCount();i<n;i++){auto helper=CreateThread(nullptr,0,worker,nullptr,0,nullptr);if(helper){CloseHandle(helper);InterlockedIncrement(&workers);}}
    }
    auto table=*reinterpret_cast<void***>(device);slot=&table[10];
    DWORD old=0,unused=0;require(VirtualProtect(slot,sizeof(void*),PAGE_READWRITE,&old)!=0,"Could not prepare pipeline timing.");
    original=reinterpret_cast<CreateCall>(*slot);
    auto ok=InterlockedCompareExchangePointer(slot,reinterpret_cast<void*>(&create),reinterpret_cast<void*>(original))==reinterpret_cast<void*>(original);
    VirtualProtect(slot,sizeof(void*),old,&unused);require(ok,"Pipeline timing could not be installed.");
    // Optional: root signature blobs for warming. A failure here only means no warming in this session.
    if(mode&(optionLearn|optionPrecompile)){
        rootSlot=&table[16];DWORD before=0;
        if(VirtualProtect(rootSlot,sizeof(void*),PAGE_READWRITE,&before)){
            auto current=reinterpret_cast<RootCall>(*rootSlot);rootOriginal=current;
            if(InterlockedCompareExchangePointer(rootSlot,reinterpret_cast<void*>(&createRoot),reinterpret_cast<void*>(current))!=reinterpret_cast<void*>(current))rootOriginal=nullptr;
            VirtualProtect(rootSlot,sizeof(void*),before,&unused);
        }
        if(rootOriginal && (mode&optionPrecompile) && workers>0){try{Exclusive guard(lock);queueWarm();}catch(...){}}
    }
}
// "pso n=… distinct=… repeats=… >16ms=… >50ms=… >100ms=… max=…ms total=…ms fail=… blob=… | learned=…(+…) roots=… ready=… reused=… store=… lib=…(…) workers=… queued=… skipped=… libserved=… stored=… warm=…/… rblobs=…"
inline std::string summary(){
    auto ms=[](LONG64 ticks){return frequency.QuadPart?static_cast<double>(ticks)*1000.0/static_cast<double>(frequency.QuadPart):0.0;};
    size_t distinct=0,learned=0,roots=0,queued=0,rootBlobCount=0;{Shared guard(lock);distinct=created.size();learned=store.records.size();roots=rootObject.size();queued=jobs.size();rootBlobCount=store.roots.size();}
    char text[640];_snprintf_s(text,_TRUNCATE,"pso n=%ld distinct=%zu repeats=%ld >16ms=%ld >50ms=%ld >100ms=%ld max=%.1fms total=%.0fms fail=%ld blob=%ld",
        calls,distinct,repeats,over16,over50,over100,ms(maxTicks),ms(totalTicks),failures,withBlob);
    std::string result=text;
    if(mode&(optionLearn|optionPrecompile)){_snprintf_s(text,_TRUNCATE," | learned=%zu(+%ld) roots=%zu ready=%ld failed=%ld reused=%ld store=%s lib=%s(%ld) workers=%ld queued=%zu skipped=%ld libserved=%ld stored=%ld warm=%ld/%ld rblobs=%zu",
        learned,learnedNew,roots,precreated,precreateFailed,reused,storeState,libraryState,libraryHits,workers,queued,skippedCreated,libraryServed,libraryStored,warmed,warmQueued,rootBlobCount);result+=text;}
    return result;
}
// Appends new events (QPC, microseconds, thread, key, creation number) to a CSV; called from the status request,
// never from the render path.
inline void dump(const std::wstring& path){
    static Event copy[4096]{};LONG total=calls;AcquireSRWLockShared(&lock);memcpy(copy,recent,sizeof(copy));ReleaseSRWLockShared(&lock);
    LONG from=written;if(total-from>4096)from=total-4096;if(from>=total)return;
    auto file=CreateFileW(path.c_str(),FILE_APPEND_DATA,FILE_SHARE_READ,nullptr,OPEN_ALWAYS,FILE_ATTRIBUTE_NORMAL,nullptr);if(file==INVALID_HANDLE_VALUE)return;
    char line[160];DWORD out=0;
    for(LONG i=from;i<total;i++){const auto& e=copy[static_cast<uint32_t>(i)%4096];
        _snprintf_s(line,_TRUNCATE,"%llu,%lld,%u,%u,%016llx,%u\r\n",e.at,frequency.QuadPart,e.micros,e.thread,e.key,e.count);WriteFile(file,line,static_cast<DWORD>(strlen(line)),&out,nullptr);}
    CloseHandle(file);InterlockedExchange(&written,total);
}
// Tests only: forget everything learned or counted in this process (the hook itself is not touched).
inline void reset(uint32_t options){
    Exclusive guard(lock);mode=options;created.clear();store.clear();rootOrdinal.clear();rootObject.clear();pending.clear();jobs.clear();inflight.clear();rootBlobs.clear();ownRoots.clear();
    for(auto& [key,pso]:ready)pso->Release();ready.clear();
    for(auto& [key,pso]:toStore)pso->Release();toStore.clear();
    calls=repeats=over16=over50=over100=failures=withBlob=0;totalTicks=maxTicks=0;written=0;storeDirty=learnedNew=reused=precreated=precreateFailed=libraryHits=libraryDirty=skippedCreated=libraryServed=libraryStored=warmQueued=warmed=0;
}
}
