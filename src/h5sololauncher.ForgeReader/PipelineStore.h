#pragma once
#include <windows.h>
#include <d3d12.h>
#include <cstdint>
#include <cstring>
#include <string>
#include <unordered_map>
#include <vector>

// "Precompilar graficos": the pipelines (PSO) Forge creates, kept as copies of their descriptors so a later session can
// create them before the game asks. Lives in Forge's LocalState (never in the repository). Root signatures cannot be
// read back from D3D12 objects, so each record names its root signature by an ordinal that a new session maps to a live
// object the first time Forge creates any learned pipeline with it. Pure data; tested in DeformationTests.
namespace h5runtime::pipelineStore {
constexpr uint64_t seed=1469598103934665603ull;
inline uint64_t fnv(uint64_t hash,const void* data,size_t length){auto p=static_cast<const unsigned char*>(data);for(size_t i=0;i<length;i++){hash^=p[i];hash*=1099511628211ull;}return hash;}
inline uint64_t bytecode(uint64_t hash,const D3D12_SHADER_BYTECODE& code){return code.pShaderBytecode&&code.BytecodeLength?fnv(fnv(hash,&code.BytecodeLength,sizeof(size_t)),code.pShaderBytecode,code.BytecodeLength):fnv(hash,"-",1);}
// Everything in the descriptor except the root signature object, Forge's own cached blob and padding bytes.
inline uint64_t contentKey(const D3D12_GRAPHICS_PIPELINE_STATE_DESC& d){
    uint64_t h=seed;
    for(auto* code:{&d.VS,&d.PS,&d.DS,&d.HS,&d.GS})h=bytecode(h,*code);
    for(UINT i=0;i<d.InputLayout.NumElements && d.InputLayout.pInputElementDescs;i++){const auto& e=d.InputLayout.pInputElementDescs[i];
        if(e.SemanticName)h=fnv(h,e.SemanticName,strlen(e.SemanticName));h=fnv(h,&e.SemanticIndex,sizeof(UINT)*2);h=fnv(h,&e.InputSlot,sizeof(UINT)*2+sizeof(D3D12_INPUT_CLASSIFICATION)+sizeof(UINT));}
    for(UINT i=0;i<d.StreamOutput.NumEntries && d.StreamOutput.pSODeclaration;i++){const auto& e=d.StreamOutput.pSODeclaration[i];
        if(e.SemanticName)h=fnv(h,e.SemanticName,strlen(e.SemanticName));h=fnv(h,&e.Stream,sizeof(UINT));h=fnv(h,&e.SemanticIndex,sizeof(UINT));h=fnv(h,&e.StartComponent,3);}
    if(d.StreamOutput.pBufferStrides)h=fnv(h,d.StreamOutput.pBufferStrides,sizeof(UINT)*d.StreamOutput.NumStrides);
    h=fnv(h,&d.StreamOutput.RasterizedStream,sizeof(UINT));
    h=fnv(h,&d.BlendState.AlphaToCoverageEnable,sizeof(BOOL)*2);
    for(const auto& t:d.BlendState.RenderTarget){h=fnv(h,&t,offsetof(D3D12_RENDER_TARGET_BLEND_DESC,RenderTargetWriteMask));h=fnv(h,&t.RenderTargetWriteMask,1);}
    h=fnv(h,&d.SampleMask,sizeof(UINT));h=fnv(h,&d.RasterizerState,sizeof(d.RasterizerState));
    const auto& z=d.DepthStencilState;h=fnv(h,&z,offsetof(D3D12_DEPTH_STENCIL_DESC,StencilReadMask));h=fnv(h,&z.StencilReadMask,2);h=fnv(h,&z.FrontFace,sizeof(z.FrontFace)*2);
    h=fnv(h,&d.IBStripCutValue,sizeof(d.IBStripCutValue));h=fnv(h,&d.PrimitiveTopologyType,sizeof(d.PrimitiveTopologyType));
    h=fnv(h,&d.NumRenderTargets,sizeof(UINT));h=fnv(h,d.RTVFormats,sizeof(d.RTVFormats));h=fnv(h,&d.DSVFormat,sizeof(d.DSVFormat));h=fnv(h,&d.SampleDesc,sizeof(d.SampleDesc));
    h=fnv(h,&d.NodeMask,sizeof(UINT));h=fnv(h,&d.Flags,sizeof(d.Flags));
    return h;
}
// Within one Forge session the root signature object completes the identity.
inline uint64_t sessionKey(const D3D12_GRAPHICS_PIPELINE_STATE_DESC& d,uint64_t content){return fnv(content,&d.pRootSignature,sizeof(void*));}
inline uint64_t shaderHash(const D3D12_SHADER_BYTECODE& c){return c.pShaderBytecode&&c.BytecodeLength?fnv(seed,c.pShaderBytecode,c.BytecodeLength):0;}

struct Element{std::string name;UINT index;DXGI_FORMAT format;UINT slot,offset;D3D12_INPUT_CLASSIFICATION kind;UINT step;};
struct Output{std::string name;UINT stream,index;BYTE start,count,slot;};
struct Record{
    uint64_t key=0;uint32_t root=0;uint64_t shaders[5]{}; // VS PS DS HS GS, 0 = none
    std::vector<Element> inputs;std::vector<Output> outputs;std::vector<UINT> strides;UINT rasterized=0;
    D3D12_BLEND_DESC blend{};UINT sampleMask=0;D3D12_RASTERIZER_DESC rasterizer{};D3D12_DEPTH_STENCIL_DESC depth{};
    D3D12_INDEX_BUFFER_STRIP_CUT_VALUE cut{};D3D12_PRIMITIVE_TOPOLOGY_TYPE topology{};UINT targets=0;DXGI_FORMAT formats[8]{};DXGI_FORMAT dsv{};DXGI_SAMPLE_DESC samples{};UINT node=0;D3D12_PIPELINE_STATE_FLAGS flags{};
};
constexpr size_t maxRecords=50000,maxShaders=65536,maxShaderSize=16u<<20;
struct Store{
    std::unordered_map<uint64_t,std::vector<unsigned char>> shaders;
    std::vector<Record> records;std::unordered_map<uint64_t,size_t> byKey;uint32_t nextRoot=0;
    std::unordered_map<uint32_t,std::vector<unsigned char>> roots; // ordinal -> serialized root signature (version 2)
    void clear(){shaders.clear();records.clear();byKey.clear();roots.clear();nextRoot=0;}
};
// Copies a descriptor. False when already known or full.
inline bool add(Store& s,const D3D12_GRAPHICS_PIPELINE_STATE_DESC& d,uint64_t key,uint32_t root){
    if(s.byKey.count(key) || s.records.size()>=maxRecords)return false;
    Record r;r.key=key;r.root=root;const D3D12_SHADER_BYTECODE* codes[5]={&d.VS,&d.PS,&d.DS,&d.HS,&d.GS};
    for(int i=0;i<5;i++){auto h=shaderHash(*codes[i]);if(h && !s.shaders.count(h)){if(s.shaders.size()>=maxShaders || codes[i]->BytecodeLength>maxShaderSize)return false;
        auto p=static_cast<const unsigned char*>(codes[i]->pShaderBytecode);s.shaders.emplace(h,std::vector<unsigned char>(p,p+codes[i]->BytecodeLength));}r.shaders[i]=h;}
    for(UINT i=0;i<d.InputLayout.NumElements && d.InputLayout.pInputElementDescs;i++){const auto& e=d.InputLayout.pInputElementDescs[i];
        r.inputs.push_back({e.SemanticName?e.SemanticName:"",e.SemanticIndex,e.Format,e.InputSlot,e.AlignedByteOffset,e.InputSlotClass,e.InstanceDataStepRate});}
    for(UINT i=0;i<d.StreamOutput.NumEntries && d.StreamOutput.pSODeclaration;i++){const auto& e=d.StreamOutput.pSODeclaration[i];
        r.outputs.push_back({e.SemanticName?e.SemanticName:"",e.Stream,e.SemanticIndex,e.StartComponent,e.ComponentCount,e.OutputSlot});}
    if(d.StreamOutput.pBufferStrides)r.strides.assign(d.StreamOutput.pBufferStrides,d.StreamOutput.pBufferStrides+d.StreamOutput.NumStrides);
    r.rasterized=d.StreamOutput.RasterizedStream;r.blend=d.BlendState;r.sampleMask=d.SampleMask;r.rasterizer=d.RasterizerState;r.depth=d.DepthStencilState;
    r.cut=d.IBStripCutValue;r.topology=d.PrimitiveTopologyType;r.targets=d.NumRenderTargets;memcpy(r.formats,d.RTVFormats,sizeof(r.formats));r.dsv=d.DSVFormat;r.samples=d.SampleDesc;r.node=d.NodeMask;r.flags=d.Flags;
    s.byKey[key]=s.records.size();s.records.push_back(std::move(r));if(root>=s.nextRoot)s.nextRoot=root+1;return true;
}
// A descriptor rebuilt from a record; points into the record and the store, which must outlive it.
struct Built{D3D12_GRAPHICS_PIPELINE_STATE_DESC desc{};std::vector<D3D12_INPUT_ELEMENT_DESC> inputs;std::vector<D3D12_SO_DECLARATION_ENTRY> outputs;};
inline bool build(const Store& s,const Record& r,ID3D12RootSignature* root,Built& b){
    b=Built{};b.desc.pRootSignature=root;D3D12_SHADER_BYTECODE* codes[5]={&b.desc.VS,&b.desc.PS,&b.desc.DS,&b.desc.HS,&b.desc.GS};
    for(int i=0;i<5;i++)if(r.shaders[i]){auto it=s.shaders.find(r.shaders[i]);if(it==s.shaders.end())return false;*codes[i]={it->second.data(),it->second.size()};}
    for(const auto& e:r.inputs)b.inputs.push_back({e.name.c_str(),e.index,e.format,e.slot,e.offset,e.kind,e.step});
    for(const auto& e:r.outputs)b.outputs.push_back({e.stream,e.name.empty()?nullptr:e.name.c_str(),e.index,e.start,e.count,e.slot});
    b.desc.InputLayout={b.inputs.empty()?nullptr:b.inputs.data(),static_cast<UINT>(b.inputs.size())};
    b.desc.StreamOutput={b.outputs.empty()?nullptr:b.outputs.data(),static_cast<UINT>(b.outputs.size()),r.strides.empty()?nullptr:r.strides.data(),static_cast<UINT>(r.strides.size()),r.rasterized};
    b.desc.BlendState=r.blend;b.desc.SampleMask=r.sampleMask;b.desc.RasterizerState=r.rasterizer;b.desc.DepthStencilState=r.depth;
    b.desc.IBStripCutValue=r.cut;b.desc.PrimitiveTopologyType=r.topology;b.desc.NumRenderTargets=r.targets;memcpy(b.desc.RTVFormats,r.formats,sizeof(r.formats));
    b.desc.DSVFormat=r.dsv;b.desc.SampleDesc=r.samples;b.desc.NodeMask=r.node;b.desc.Flags=r.flags;return true;
}

struct Writer{std::vector<unsigned char> b;
    template<class T>void put(const T& v){auto p=reinterpret_cast<const unsigned char*>(&v);b.insert(b.end(),p,p+sizeof(T));}
    void bytes(const void* p,size_t n){auto c=static_cast<const unsigned char*>(p);b.insert(b.end(),c,c+n);}
    void text(const std::string& s){put(static_cast<uint16_t>(s.size()));bytes(s.data(),s.size());}};
struct Reader{const unsigned char* p;size_t n,at=0;bool ok=true;
    template<class T>T get(){T v{};if(!ok || n-at<sizeof(T)){ok=false;return v;}memcpy(&v,p+at,sizeof(T));at+=sizeof(T);return v;}
    std::string text(){auto k=get<uint16_t>();if(!ok || n-at<k){ok=false;return {};}std::string s(reinterpret_cast<const char*>(p+at),k);at+=k;return s;}};
constexpr uint32_t magic=0x4C503548,version=2; // "H5PL"; version 1 files (no root signatures) still load
constexpr size_t maxRoots=4096,maxRootSize=64u<<10;
inline std::vector<unsigned char> save(const Store& s){
    Writer w;w.put(magic);w.put(version);w.put(s.nextRoot);
    w.put(static_cast<uint32_t>(s.shaders.size()));for(const auto& [hash,code]:s.shaders){w.put(hash);w.put(static_cast<uint32_t>(code.size()));w.bytes(code.data(),code.size());}
    w.put(static_cast<uint32_t>(s.records.size()));
    for(const auto& r:s.records){w.put(r.key);w.put(r.root);for(auto h:r.shaders)w.put(h);
        w.put(static_cast<uint32_t>(r.inputs.size()));for(const auto& e:r.inputs){w.text(e.name);w.put(e.index);w.put(e.format);w.put(e.slot);w.put(e.offset);w.put(e.kind);w.put(e.step);}
        w.put(static_cast<uint32_t>(r.outputs.size()));for(const auto& e:r.outputs){w.text(e.name);w.put(e.stream);w.put(e.index);w.put(e.start);w.put(e.count);w.put(e.slot);}
        w.put(static_cast<uint32_t>(r.strides.size()));for(auto x:r.strides)w.put(x);
        w.put(r.rasterized);w.put(r.blend);w.put(r.sampleMask);w.put(r.rasterizer);w.put(r.depth);w.put(r.cut);w.put(r.topology);w.put(r.targets);w.put(r.formats);w.put(r.dsv);w.put(r.samples);w.put(r.node);w.put(r.flags);}
    w.put(static_cast<uint32_t>(s.roots.size()));for(const auto& [ordinal,blob]:s.roots){w.put(ordinal);w.put(static_cast<uint32_t>(blob.size()));w.bytes(blob.data(),blob.size());}
    w.put(fnv(seed,w.b.data(),w.b.size()));return w.b;
}
// Rejects anything damaged, truncated, padded or inconsistent: checksum, limits, every shader against its hash and every
// record against its key. On false the output is untouched.
inline bool load(const unsigned char* data,size_t size,Store& out){
    if(!data || size<20)return false;uint64_t sum;memcpy(&sum,data+size-8,8);if(fnv(seed,data,size-8)!=sum)return false;
    Reader r{data,size-8};Store s;if(r.get<uint32_t>()!=magic)return false;auto fileVersion=r.get<uint32_t>();if(fileVersion!=1 && fileVersion!=version)return false;s.nextRoot=r.get<uint32_t>();
    auto shaders=r.get<uint32_t>();if(!r.ok || shaders>maxShaders)return false;
    for(uint32_t i=0;i<shaders;i++){auto hash=r.get<uint64_t>();auto length=r.get<uint32_t>();if(!r.ok || length==0 || length>maxShaderSize || r.n-r.at<length)return false;
        std::vector<unsigned char> code(r.p+r.at,r.p+r.at+length);r.at+=length;if(fnv(seed,code.data(),code.size())!=hash || !s.shaders.emplace(hash,std::move(code)).second)return false;}
    auto records=r.get<uint32_t>();if(!r.ok || records>maxRecords)return false;
    for(uint32_t i=0;i<records;i++){Record x;x.key=r.get<uint64_t>();x.root=r.get<uint32_t>();for(auto& h:x.shaders)h=r.get<uint64_t>();
        auto inputs=r.get<uint32_t>();if(!r.ok || inputs>D3D12_IA_VERTEX_INPUT_STRUCTURE_ELEMENT_COUNT)return false;
        for(uint32_t k=0;k<inputs;k++){Element e;e.name=r.text();e.index=r.get<UINT>();e.format=r.get<DXGI_FORMAT>();e.slot=r.get<UINT>();e.offset=r.get<UINT>();e.kind=r.get<D3D12_INPUT_CLASSIFICATION>();e.step=r.get<UINT>();x.inputs.push_back(std::move(e));}
        auto outputs=r.get<uint32_t>();if(!r.ok || outputs>D3D12_SO_STREAM_COUNT*D3D12_SO_OUTPUT_COMPONENT_COUNT)return false;
        for(uint32_t k=0;k<outputs;k++){Output e;e.name=r.text();e.stream=r.get<UINT>();e.index=r.get<UINT>();e.start=r.get<BYTE>();e.count=r.get<BYTE>();e.slot=r.get<BYTE>();x.outputs.push_back(std::move(e));}
        auto strides=r.get<uint32_t>();if(!r.ok || strides>D3D12_SO_BUFFER_SLOT_COUNT)return false;for(uint32_t k=0;k<strides;k++)x.strides.push_back(r.get<UINT>());
        x.rasterized=r.get<UINT>();x.blend=r.get<D3D12_BLEND_DESC>();x.sampleMask=r.get<UINT>();x.rasterizer=r.get<D3D12_RASTERIZER_DESC>();x.depth=r.get<D3D12_DEPTH_STENCIL_DESC>();
        x.cut=r.get<D3D12_INDEX_BUFFER_STRIP_CUT_VALUE>();x.topology=r.get<D3D12_PRIMITIVE_TOPOLOGY_TYPE>();x.targets=r.get<UINT>();for(auto& f:x.formats)f=r.get<DXGI_FORMAT>();
        x.dsv=r.get<DXGI_FORMAT>();x.samples=r.get<DXGI_SAMPLE_DESC>();x.node=r.get<UINT>();x.flags=r.get<D3D12_PIPELINE_STATE_FLAGS>();
        if(!r.ok || x.root>=s.nextRoot || x.targets>8 || s.byKey.count(x.key))return false;
        Built b;if(!build(s,x,nullptr,b) || contentKey(b.desc)!=x.key)return false;
        s.byKey[x.key]=s.records.size();s.records.push_back(std::move(x));}
    if(fileVersion>=2){auto roots=r.get<uint32_t>();if(!r.ok || roots>maxRoots)return false;
        for(uint32_t i=0;i<roots;i++){auto ordinal=r.get<uint32_t>();auto length=r.get<uint32_t>();
            if(!r.ok || ordinal>=s.nextRoot || length==0 || length>maxRootSize || r.n-r.at<length)return false;
            if(!s.roots.emplace(ordinal,std::vector<unsigned char>(r.p+r.at,r.p+r.at+length)).second)return false;r.at+=length;}}
    if(!r.ok || r.at!=r.n)return false;out=std::move(s);return true;
}
}
