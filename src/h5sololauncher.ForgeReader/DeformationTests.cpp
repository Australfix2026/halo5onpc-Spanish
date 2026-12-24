#ifdef NDEBUG
#undef NDEBUG
#endif
#include "DeformationOutput.h"
#include "PipelineTiming.h"
#include <fstream>
#include <vector>
#include <dxgi1_4.h>
#include <d3dcompiler.h>
#include <wrl/client.h>
#include <cassert>
#include <cstdio>
using Microsoft::WRL::ComPtr;
using namespace h5runtime::deformation;
static void check(HRESULT hr){assert(SUCCEEDED(hr));}
int main(){
    ComPtr<IDXGIFactory4> factory;check(CreateDXGIFactory1(IID_PPV_ARGS(&factory)));
    ComPtr<IDXGIAdapter> adapter;check(factory->EnumWarpAdapter(IID_PPV_ARGS(&adapter)));
    ComPtr<ID3D12Device> device;check(D3D12CreateDevice(adapter.Get(),D3D_FEATURE_LEVEL_11_0,IID_PPV_ARGS(&device)));
    D3D12_COMMAND_QUEUE_DESC q{};ComPtr<ID3D12CommandQueue> queue;check(device->CreateCommandQueue(&q,IID_PPV_ARGS(&queue)));
    ComPtr<ID3D12CommandAllocator> allocator;check(device->CreateCommandAllocator(D3D12_COMMAND_LIST_TYPE_DIRECT,IID_PPV_ARGS(&allocator)));
    ComPtr<ID3D12GraphicsCommandList> list;check(device->CreateCommandList(0,D3D12_COMMAND_LIST_TYPE_DIRECT,allocator.Get(),nullptr,IID_PPV_ARGS(&list)));
    D3D12_ROOT_PARAMETER parameter{};parameter.ParameterType=D3D12_ROOT_PARAMETER_TYPE_32BIT_CONSTANTS;parameter.Constants.Num32BitValues=1;parameter.ShaderVisibility=D3D12_SHADER_VISIBILITY_VERTEX;
    D3D12_ROOT_SIGNATURE_DESC rootDesc{};rootDesc.NumParameters=1;rootDesc.pParameters=&parameter;rootDesc.Flags=D3D12_ROOT_SIGNATURE_FLAG_ALLOW_STREAM_OUTPUT;
    ComPtr<ID3DBlob> serialized,error;check(D3D12SerializeRootSignature(&rootDesc,D3D_ROOT_SIGNATURE_VERSION_1,&serialized,&error));
    ComPtr<ID3D12RootSignature> root;check(device->CreateRootSignature(0,serialized->GetBufferPointer(),serialized->GetBufferSize(),IID_PPV_ARGS(&root)));
    const char* shader="cbuffer Weights:register(b0){float weight;} struct V{float4 position:POSITION;float4 normal:NORMAL;}; V main(uint id:SV_VertexID){V v;v.position=float4(id+weight,2*weight,3,1);v.normal=float4(0,0,1,0);return v;}";
    ComPtr<ID3DBlob> vs;check(D3DCompile(shader,strlen(shader),nullptr,nullptr,nullptr,"main","vs_5_0",0,0,&vs,&error));
    D3D12_SO_DECLARATION_ENTRY entries[]={{0,"POSITION",0,0,4,0},{0,"NORMAL",0,0,4,0}};UINT stride=32;
    D3D12_GRAPHICS_PIPELINE_STATE_DESC psoDesc{};psoDesc.pRootSignature=root.Get();psoDesc.VS={vs->GetBufferPointer(),vs->GetBufferSize()};psoDesc.StreamOutput={entries,2,&stride,1,D3D12_SO_NO_RASTERIZED_STREAM};
    psoDesc.RasterizerState.FillMode=D3D12_FILL_MODE_SOLID;psoDesc.RasterizerState.CullMode=D3D12_CULL_MODE_NONE;psoDesc.SampleMask=UINT_MAX;psoDesc.SampleDesc.Count=1;psoDesc.PrimitiveTopologyType=D3D12_PRIMITIVE_TOPOLOGY_TYPE_POINT;
    ComPtr<ID3D12PipelineState> pso;check(device->CreateGraphicsPipelineState(&psoDesc,IID_PPV_ARGS(&pso)));
    auto buffer=[&](D3D12_HEAP_TYPE type,D3D12_RESOURCE_STATES state){
        D3D12_HEAP_PROPERTIES props{};props.Type=type;D3D12_RESOURCE_DESC desc{};desc.Dimension=D3D12_RESOURCE_DIMENSION_BUFFER;desc.Width=4096;desc.Height=1;desc.DepthOrArraySize=1;desc.MipLevels=1;desc.SampleDesc.Count=1;desc.Layout=D3D12_TEXTURE_LAYOUT_ROW_MAJOR;
        ComPtr<ID3D12Resource> result;check(device->CreateCommittedResource(&props,D3D12_HEAP_FLAG_NONE,&desc,state,nullptr,IID_PPV_ARGS(&result)));return result;
    };
    auto output=buffer(D3D12_HEAP_TYPE_DEFAULT,D3D12_RESOURCE_STATE_COPY_DEST),upload=buffer(D3D12_HEAP_TYPE_UPLOAD,D3D12_RESOURCE_STATE_GENERIC_READ),readback=buffer(D3D12_HEAP_TYPE_READBACK,D3D12_RESOURCE_STATE_COPY_DEST);
    void* mapped;D3D12_RANGE none{0,0};check(upload->Map(0,&none,&mapped));memset(mapped,0xa5,4096);memset(static_cast<char*>(mapped)+2048,0,16);upload->Unmap(0,nullptr);
    list->CopyBufferRegion(output.Get(),0,upload.Get(),0,4096);
    auto transition=[&](D3D12_RESOURCE_STATES before,D3D12_RESOURCE_STATES after){D3D12_RESOURCE_BARRIER b{};b.Type=D3D12_RESOURCE_BARRIER_TYPE_TRANSITION;b.Transition={output.Get(),D3D12_RESOURCE_BARRIER_ALL_SUBRESOURCES,before,after};list->ResourceBarrier(1,&b);};
    // Multiple faces in one pool, nonzero offsets, and reuse of a dirty counter.
    // A missing reset causes the second draw to append or overflow; sentinel
    // checks catch an output view that can overwrite its neighbor/counter.
    for(unsigned pass=0;pass<3;++pass){
        UINT offset=pass==1?512:128;constexpr UINT count=5,size=count*32;
        resetCounter(list.Get(),output.Get(),offset+size,upload.Get(),2048);
        transition(D3D12_RESOURCE_STATE_COPY_DEST,D3D12_RESOURCE_STATE_STREAM_OUT);
        auto view=outputView(output->GetGPUVirtualAddress(),4096,offset,size);bindOutput(list.Get(),view);
        list->SetPipelineState(pso.Get());list->SetGraphicsRootSignature(root.Get());float weight=static_cast<float>(pass+1);UINT bits;memcpy(&bits,&weight,4);list->SetGraphicsRoot32BitConstant(0,bits,0);
        list->DrawInstanced(count,1,0,0);list->SOSetTargets(0,0,nullptr);
        transition(D3D12_RESOURCE_STATE_STREAM_OUT,D3D12_RESOURCE_STATE_COPY_DEST);
    }
    transition(D3D12_RESOURCE_STATE_COPY_DEST,D3D12_RESOURCE_STATE_COPY_SOURCE);list->CopyBufferRegion(readback.Get(),0,output.Get(),0,4096);check(list->Close());
    ID3D12CommandList* submit[]={list.Get()};queue->ExecuteCommandLists(1,submit);ComPtr<ID3D12Fence> fence;check(device->CreateFence(0,D3D12_FENCE_FLAG_NONE,IID_PPV_ARGS(&fence)));check(queue->Signal(fence.Get(),1));HANDLE done=CreateEventW(nullptr,FALSE,FALSE,nullptr);assert(done);check(fence->SetEventOnCompletion(1,done));assert(WaitForSingleObject(done,30000)==WAIT_OBJECT_0);CloseHandle(done);
    D3D12_RANGE range{0,4096};check(readback->Map(0,&range,&mapped));auto data=static_cast<unsigned char*>(mapped);
    for(UINT offset:{128u,512u}){float weight=offset==128?3.0f:2.0f;for(UINT i=0;i<5;++i){auto v=reinterpret_cast<float*>(data+offset+i*32);assert(v[0]==i+weight && v[1]==2*weight && v[2]==3 && v[3]==1 && v[4]==0 && v[5]==0 && v[6]==1 && v[7]==0);}assert(*reinterpret_cast<UINT*>(data+offset+160)==160);}
    for(UINT i=0;i<4096;++i)if(!(i>=128 && i<292) && !(i>=512 && i<676))assert(data[i]==(i>=2048 && i<2064?0:0xa5));
    readback->Unmap(0,&none);assert(!validSize(0) && !validSize(33) && !validSize(UINT_MAX));
    bool rejected=false;try{outputView(4096,160,0,160);}catch(const std::exception&){rejected=true;}assert(rejected);
    // H5-019 diagnostics: the recorded layout names every entry, its components and the buffer strides.
    UINT strides[4]={32,0,0,0};D3D12_STREAM_OUTPUT_DESC so{entries,2,strides,4,D3D12_SO_NO_RASTERIZED_STREAM};
    assert(describe(so,1200,3400)=="so entries=2 [0] s0 POSITION0 c0+4 slot0 [1] s0 NORMAL0 c0+4 slot0 strides=32,0,0,0 vs=1200 gs=3400");
    D3D12_SO_DECLARATION_ENTRY gap[]={{0,nullptr,0,0,2,0}};D3D12_STREAM_OUTPUT_DESC partial{gap,1,strides,1,0};
    assert(describe(partial,0,0)=="so entries=1 [0] s0 (gap)0 c0+2 slot0 strides=32 vs=0 gs=0");
    {   // Performance stage 1: the timing wrapper keys pipelines by content, counts recreations and dumps each event once.
        namespace p=h5runtime::pipelines;QueryPerformanceFrequency(&p::frequency);
        p::original=reinterpret_cast<p::CreateCall>((*reinterpret_cast<void***>(device.Get()))[10]);
        auto bytes=static_cast<const unsigned char*>(vs->GetBufferPointer());std::vector<unsigned char> copy(bytes,bytes+vs->GetBufferSize());
        auto again=psoDesc;again.VS={copy.data(),copy.size()};assert(h5runtime::pipelineStore::contentKey(psoDesc)==h5runtime::pipelineStore::contentKey(again));
        auto other=psoDesc;other.RasterizerState.FrontCounterClockwise=!other.RasterizerState.FrontCounterClockwise;assert(h5runtime::pipelineStore::contentKey(other)!=h5runtime::pipelineStore::contentKey(psoDesc));
        ComPtr<ID3D12PipelineState> first,second;check(p::create(device.Get(),&psoDesc,IID_PPV_ARGS(&first)));check(p::create(device.Get(),&again,IID_PPV_ARGS(&second)));
        assert(first && second && p::calls==2 && p::repeats==1 && p::created.size()==1 && p::failures==0);
        assert(p::summary().rfind("pso n=2 distinct=1 repeats=1 ",0)==0);
        wchar_t temp[MAX_PATH]{};GetTempPathW(MAX_PATH,temp);std::wstring path=std::wstring(temp)+L"h5-pso-test.csv";DeleteFileW(path.c_str());
        p::dump(path);p::dump(path);
        std::ifstream csv(path);std::string line,last;int lines=0;while(std::getline(csv,line)){lines++;last=line;}csv.close();DeleteFileW(path.c_str());
        assert(lines==2 && last.substr(last.rfind(',')+1).rfind("2",0)==0);
    }
    {   // "Precompilar graficos": store round trip, damaged files, library fallback, learning, precreation and reuse.
        namespace s=h5runtime::pipelineStore;namespace p=h5runtime::pipelines;
        auto other=psoDesc;other.RasterizerState.FrontCounterClockwise=!other.RasterizerState.FrontCounterClockwise;
        s::Store store;auto key=s::contentKey(psoDesc);assert(s::add(store,psoDesc,key,0) && !s::add(store,psoDesc,key,0) && s::add(store,other,s::contentKey(other),0));
        assert(store.records.size()==2 && store.shaders.size()==1 && store.nextRoot==1);
        auto bytes=s::save(store);s::Store loaded;assert(s::load(bytes.data(),bytes.size(),loaded) && loaded.records.size()==2 && loaded.nextRoot==1);
        s::Built built;assert(s::build(loaded,loaded.records[0],root.Get(),built) && s::contentKey(built.desc)==key);
        ComPtr<ID3D12PipelineState> rebuilt;check(device->CreateGraphicsPipelineState(&built.desc,IID_PPV_ARGS(&rebuilt)));
        for(size_t at:{size_t(0),size_t(13),bytes.size()/2,bytes.size()-1}){auto bad=bytes;bad[at]^=0x40;s::Store out;assert(!s::load(bad.data(),bad.size(),out) && out.records.empty());}
        {s::Store out;assert(!s::load(bytes.data(),bytes.size()-9,out));auto longer=bytes;longer.push_back(0);assert(!s::load(longer.data(),longer.size(),out));assert(!s::load(nullptr,0,out) && out.records.empty());}
        std::vector<unsigned char> garbage(64,0x5a);const char* state="off";auto library=p::openLibrary(device.Get(),garbage,state);
        assert((library && strcmp(state,"reset")==0 && garbage.empty()) || (!library && strcmp(state,"unsupported")==0));
        if(library)library->Release();
        // Session 1 learns both pipelines. Session 2 maps the root signature on Forge's first creation, precreates the rest and serves it.
        p::reset(p::optionTiming|p::optionLearn);p::device=device.Get();
        ComPtr<ID3D12PipelineState> a,b;check(p::create(device.Get(),&psoDesc,IID_PPV_ARGS(&a)));check(p::create(device.Get(),&other,IID_PPV_ARGS(&b)));
        assert(p::store.records.size()==2 && p::learnedNew==2 && p::storeDirty==1 && p::reused==0);
        auto learned=s::save(p::store);
        p::reset(p::optionTiming|p::optionLearn|p::optionPrecompile);p::device=device.Get();assert(s::load(learned.data(),learned.size(),p::store));
        p::wake=CreateEventW(nullptr,FALSE,FALSE,nullptr);assert(p::wake);
        ComPtr<ID3D12PipelineState> c;check(p::create(device.Get(),&psoDesc,IID_PPV_ARGS(&c)));
        // Forge already created psoDesc in this session: the helpers skip it and precreate only the other one.
        assert(p::pending.size()==1 && p::reused==0);p::drain();assert(p::pending.empty() && p::jobs.empty() && p::precreated==1 && p::skippedCreated==1 && p::precreateFailed==0);
        p::pending.push_back(0);p::drain();assert(p::precreated==1 && p::skippedCreated==2 && p::inflight.empty()); // queued again: nothing created twice
        ComPtr<ID3D12PipelineState> d;check(p::create(device.Get(),&other,IID_PPV_ARGS(&d)));
        assert(d && p::reused==1 && p::learnedNew==0 && p::store.records.size()==2);
        assert(p::summary().find("reused=1")!=std::string::npos);
        // Library: Forge's own compile is queued and stored by a helper; a later session loads it by content key.
        {std::vector<unsigned char> emptyBlob;const char* libState="off";p::library=p::openLibrary(device.Get(),emptyBlob,libState);
            if(p::library){
                p::reset(p::optionTiming|p::optionPrecompile);p::device=device.Get();
                ComPtr<ID3D12PipelineState> e;check(p::create(device.Get(),&psoDesc,IID_PPV_ARGS(&e)));
                assert(p::toStore.size()==1 && p::libraryServed==0);p::drain();assert(p::toStore.empty() && p::libraryStored==1 && p::libraryDirty==1);
                p::reset(p::optionTiming|p::optionPrecompile);p::device=device.Get(); // next session, same library
                ComPtr<ID3D12PipelineState> f;check(p::create(device.Get(),&psoDesc,IID_PPV_ARGS(&f)));
                assert(f && p::libraryServed==1 && p::toStore.empty());
                ComPtr<ID3D12PipelineState> g;check(p::create(device.Get(),&other,IID_PPV_ARGS(&g))); // not in the library: compiled and queued
                assert(g && p::libraryServed==1 && p::toStore.size()==1);
                assert(p::summary().find("libserved=1 stored=0")!=std::string::npos);
                p::reset(0);p::library->Release();p::library=nullptr;}}
        // Warming: session 1 keeps the root signature blob; session 2 recreates it at install and fills the library
        // before Forge asks, then Forge's own request loads the library copy with its own root signature.
        {p::rootOriginal=[](ID3D12Device* d,UINT n,const void* b,SIZE_T s,REFIID r,void** o)->HRESULT{return d->CreateRootSignature(n,b,s,r,o);};
            p::reset(p::optionTiming|p::optionLearn|p::optionPrecompile);p::device=device.Get();
            ComPtr<ID3D12RootSignature> captured;check(p::createRoot(device.Get(),0,serialized->GetBufferPointer(),serialized->GetBufferSize(),IID_PPV_ARGS(&captured)));
            assert(p::rootBlobs.size()==1);auto withRoot=psoDesc;withRoot.pRootSignature=captured.Get();
            ComPtr<ID3D12PipelineState> h;check(p::create(device.Get(),&withRoot,IID_PPV_ARGS(&h)));
            assert(p::store.records.size()==1 && p::store.roots.size()==1 && p::store.roots.begin()->second.size()==serialized->GetBufferSize());
            auto saved=s::save(p::store);s::Store again;assert(s::load(saved.data(),saved.size(),again) && again.roots.size()==1 && again.roots.at(0)==p::store.roots.at(0));
            {s::Store plain;assert(s::add(plain,psoDesc,s::contentKey(psoDesc),0));auto v2=s::save(plain);  // version 1 files (no root section) still load
                std::vector<unsigned char> v1(v2.begin(),v2.end()-12);uint32_t one=1;memcpy(v1.data()+4,&one,4);auto sum=s::fnv(s::seed,v1.data(),v1.size());
                v1.insert(v1.end(),reinterpret_cast<unsigned char*>(&sum),reinterpret_cast<unsigned char*>(&sum)+8);s::Store old;assert(s::load(v1.data(),v1.size(),old) && old.records.size()==1 && old.roots.empty());}
            std::vector<unsigned char> emptyLibrary;const char* warmState="off";p::library=p::openLibrary(device.Get(),emptyLibrary,warmState);
            if(p::library){
                p::reset(p::optionTiming|p::optionLearn|p::optionPrecompile);p::device=device.Get();assert(s::load(saved.data(),saved.size(),p::store));
                p::wake=CreateEventW(nullptr,FALSE,FALSE,nullptr);
                {p::Exclusive guard(p::lock);p::queueWarm();}assert(p::warmQueued==1 && p::ownRoots.size()<=1);
                p::drain();assert(p::jobs.empty() && p::ready.empty());
                if(!p::ownRoots.empty()){assert(p::warmed==1 && p::libraryStored==1);
                    ComPtr<ID3D12PipelineState> k;check(p::create(device.Get(),&psoDesc,IID_PPV_ARGS(&k)));
                    assert(k && p::libraryServed==1 && p::pending.empty() && p::rootObject.at(0)==root.Get());}
                p::reset(0);p::library->Release();p::library=nullptr;}
            p::rootOriginal=nullptr;}
        CloseHandle(p::wake);p::wake=nullptr;p::reset(0);
    }
    puts("PASS: GPU deformation output, pipeline timing keys/repeats/dump, pipeline store/precreation/reuse, animated weights, shared pool slices, counter reset/reuse and untouched neighboring bytes.");
}
