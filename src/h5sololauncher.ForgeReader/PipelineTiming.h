#pragma once
#include "RuntimeSupport.h"
#include "PipelineStore.h"
#include <d3d12.h>
#include <deque>
#include <unordered_map>

// Forge's graphics pipelines (PSO), through ID3D12Device::CreateGraphicsPipelineState (shared D3D12Core vtable slot 10).
// Options from the launcher (CampaignDeformation request):
//  2 = timing (stage 1): QPC per creation, repeats by session key; summary in the status message, events in diag\pso.csv.
//  4 = learning: copy each new descriptor to LocalState\h5sololauncher\graphics\learned.h5pso (saved every minute).
//  8 = "Precompilar graficos": when Forge first creates a learned pipeline with a root signature, a background thread
//      creates every other learned pipeline of that root signature (through an ID3D12PipelineLibrary saved next to the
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
inline ID3D12PipelineLibrary* library=nullptr;
inline std::vector<unsigned char> libraryBlob;                       // must outlive the library
inline SRWLOCK libraryLock=SRWLOCK_INIT;
inline const char* libraryState="off";

inline void learn(const D3D12_GRAPHICS_PIPELINE_STATE_DESC& d,uint64_t content){
    try{
        Exclusive guard(lock);
        void* root=d.pRootSignature;uint32_t ordinal=0;
        auto found=rootOrdinal.find(root);
        if(found!=rootOrdinal.end())ordinal=found->second;
        else{
            // A root signature seen for the first time: if this pipeline was learned before, its ordinal names it.
            auto learned=store.byKey.find(content);bool known=learned!=store.byKey.end() && !rootObject.count(store.records[learned->second].root);
            ordinal=known?store.records[learned->second].root:store.nextRoot++;
            rootOrdinal[root]=ordinal;if(d.pRootSignature)d.pRootSignature->AddRef();rootObject[ordinal]=d.pRootSignature;
            if(known && (mode&optionPrecompile) && wake){pending.push_back(ordinal);SetEvent(wake);}
        }
        if((mode&optionLearn) && pipelineStore::add(store,d,content,ordinal)){InterlockedExchange(&storeDirty,1);InterlockedIncrement(&learnedNew);}
    }catch(...){}
}
inline HRESULT STDMETHODCALLTYPE create(ID3D12Device* caller,const D3D12_GRAPHICS_PIPELINE_STATE_DESC* desc,REFIID riid,void** state){
    LARGE_INTEGER start{},end{};QueryPerformanceCounter(&start);
    uint64_t content=0,session=0;
    __try{if(desc){content=pipelineStore::contentKey(*desc);session=pipelineStore::sessionKey(*desc,content);}}__except(EXCEPTION_EXECUTE_HANDLER){content=session=0;}
    HRESULT result=E_FAIL;bool served=false;
    if(session && state && (mode&optionPrecompile)){
        ID3D12PipelineState* hit=nullptr;AcquireSRWLockShared(&lock);auto it=ready.find(session);if(it!=ready.end()){hit=it->second;hit->AddRef();}ReleaseSRWLockShared(&lock);
        if(hit){result=hit->QueryInterface(riid,state);hit->Release();served=SUCCEEDED(result);if(served)InterlockedIncrement(&reused);}
    }
    if(!served)result=original(caller,desc,riid,state);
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
    if(content && !served && SUCCEEDED(result) && (mode&(optionLearn|optionPrecompile)))learn(*desc,content);
    return result;
}
// Creates every learned pipeline of one mapped root signature. Runs on the helper's own thread, never Forge's.
inline void precreate(uint32_t ordinal){
    std::vector<size_t> indexes;ID3D12RootSignature* root=nullptr;
    {Shared guard(lock);auto r=rootObject.find(ordinal);if(r==rootObject.end())return;root=r->second;
        for(size_t i=0;i<store.records.size();i++)if(store.records[i].root==ordinal)indexes.push_back(i);}
    for(auto i:indexes){
        try{
            pipelineStore::Record record;pipelineStore::Built built;uint64_t key=0;
            {Shared guard(lock);record=store.records[i];if(!pipelineStore::build(store,record,root,built))continue;key=pipelineStore::sessionKey(built.desc,record.key);if(ready.count(key))continue;}
            wchar_t name[24];swprintf_s(name,L"%016llx",static_cast<unsigned long long>(record.key));
            ID3D12PipelineState* pso=nullptr;HRESULT hr=E_FAIL;
            if(library){Exclusive guard(libraryLock);hr=library->LoadGraphicsPipeline(name,&built.desc,IID_PPV_ARGS(&pso));}
            if(SUCCEEDED(hr) && pso)InterlockedIncrement(&libraryHits);
            else{pso=nullptr;hr=original(device,&built.desc,IID_PPV_ARGS(&pso));
                if(SUCCEEDED(hr) && pso && library){Exclusive guard(libraryLock);if(SUCCEEDED(library->StorePipeline(name,pso)))InterlockedExchange(&libraryDirty,1);}}
            if(FAILED(hr) || !pso){InterlockedIncrement(&precreateFailed);continue;}
            Exclusive guard(lock);if(ready.emplace(key,pso).second)InterlockedIncrement(&precreated);else pso->Release();
        }catch(...){InterlockedIncrement(&precreateFailed);}
    }
}
inline void drain(){for(;;){uint32_t ordinal=0;{Exclusive guard(lock);if(pending.empty())return;ordinal=pending.front();pending.pop_front();}precreate(ordinal);}}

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
inline DWORD WINAPI background(void*){for(;;){WaitForSingleObject(wake,60000);drain();persist();}}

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
    }
    auto table=*reinterpret_cast<void***>(device);slot=&table[10];
    DWORD old=0,unused=0;require(VirtualProtect(slot,sizeof(void*),PAGE_READWRITE,&old)!=0,"Could not prepare pipeline timing.");
    original=reinterpret_cast<CreateCall>(*slot);
    auto ok=InterlockedCompareExchangePointer(slot,reinterpret_cast<void*>(&create),reinterpret_cast<void*>(original))==reinterpret_cast<void*>(original);
    VirtualProtect(slot,sizeof(void*),old,&unused);require(ok,"Pipeline timing could not be installed.");
}
// "pso n=… distinct=… repeats=… >16ms=… >50ms=… >100ms=… max=…ms total=…ms fail=… blob=… | learned=…(+…) roots=… ready=… reused=… store=… lib=…(…)"
inline std::string summary(){
    auto ms=[](LONG64 ticks){return frequency.QuadPart?static_cast<double>(ticks)*1000.0/static_cast<double>(frequency.QuadPart):0.0;};
    size_t distinct=0,learned=0,roots=0;{Shared guard(lock);distinct=created.size();learned=store.records.size();roots=rootObject.size();}
    char text[400];_snprintf_s(text,_TRUNCATE,"pso n=%ld distinct=%zu repeats=%ld >16ms=%ld >50ms=%ld >100ms=%ld max=%.1fms total=%.0fms fail=%ld blob=%ld",
        calls,distinct,repeats,over16,over50,over100,ms(maxTicks),ms(totalTicks),failures,withBlob);
    std::string result=text;
    if(mode&(optionLearn|optionPrecompile)){_snprintf_s(text,_TRUNCATE," | learned=%zu(+%ld) roots=%zu ready=%ld failed=%ld reused=%ld store=%s lib=%s(%ld)",
        learned,learnedNew,roots,precreated,precreateFailed,reused,storeState,libraryState,libraryHits);result+=text;}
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
    Exclusive guard(lock);mode=options;created.clear();store.clear();rootOrdinal.clear();rootObject.clear();pending.clear();
    for(auto& [key,pso]:ready)pso->Release();ready.clear();
    calls=repeats=over16=over50=over100=failures=withBlob=0;totalTicks=maxTicks=0;written=0;storeDirty=learnedNew=reused=precreated=precreateFailed=libraryHits=libraryDirty=0;
}
}
