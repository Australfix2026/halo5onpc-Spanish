#include "MenuAssets.h"
#include "UiGuards.h"
#include "UiRetention.h"
#include <intrin.h>

namespace h5runtime::campaignUi {
struct Request{uint32_t magic,version,operation,status;uint64_t creation;uint32_t phase,retained,rebound,rejected;char message[512];wchar_t configuration[2048];char sha256[65];unsigned char padding[7];};
static_assert(sizeof(Request)==4720);
static std::vector<menuAssets::Root> entries;
static std::vector<menuAssets::Proof> versions;
static uint64_t base=0,creation=0;
static uint64_t unicodeType=0;
static std::string digest;
static volatile LONG armed=0,rebound=0,rejected=0,hits=0,fault=0;
static bool attempted=false;
static PVOID handler=nullptr;
static SRWLOCK operationLock=SRWLOCK_INIT;
// H5-014 (Forge closes or hangs when a mission is abandoned). Options set by the launcher when arming:
// 1 = log every change of the game state seen by the cache-marking trap to LocalState\h5sololauncher\diag\ui-retention.log
//     (one line per change, flushed, so it survives a crash);
// 2 = release the retention once the game leaves campaign mode (mode != 1 after a campaign was active), so the native
//     cache can evict the retained menus normally on the way back to the main menu. Unreadable states keep retaining
//     (the previous behaviour). A second mission in the same Forge session still needs Play again.
constexpr uint8_t optionDiagnose=1,optionRelease=2;
static uint8_t options=0;
using uiRetention::GameState;
static GameState gameState(){
    __try{
        auto slots=reinterpret_cast<uint64_t*>(__readgsqword(0x58));if(!slots)return {0xfffffffe,0,0,0};
        auto tls=slots[*reinterpret_cast<uint32_t*>(base+0x5f1d56c)];if(!tls)return {0xfffffffe,0,0,0};
        auto game=*reinterpret_cast<uint64_t*>(tls+0x15a0);if(!game)return {0xfffffffd,0,0,0};
        return {*reinterpret_cast<uint32_t*>(game+0x3603c),*reinterpret_cast<uint32_t*>(game+8),*reinterpret_cast<uint8_t*>(game+0x56748),*reinterpret_cast<uint8_t*>(game+1)};
    }__except(EXCEPTION_EXECUTE_HANDLER){return {0xfffffffc,0,0,0};}
}
static void appendLine(const char* text){
    HMODULE self=nullptr;
    if(!GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS|GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,reinterpret_cast<LPCWSTR>(&appendLine),&self))return;
    wchar_t path[MAX_PATH]{};auto size=GetModuleFileNameW(self,path,MAX_PATH);if(!size || size>=MAX_PATH)return;
    std::wstring folder(path);for(int up=0;up<3;up++){auto at=folder.find_last_of(L'\\');if(at==std::wstring::npos)return;folder.resize(at);}
    folder+=L"\\diag";CreateDirectoryW(folder.c_str(),nullptr);
    auto file=CreateFileW((folder+L"\\ui-retention.log").c_str(),FILE_APPEND_DATA,FILE_SHARE_READ,nullptr,OPEN_ALWAYS,FILE_ATTRIBUTE_NORMAL,nullptr);
    if(file==INVALID_HANDLE_VALUE)return;DWORD written=0;WriteFile(file,text,static_cast<DWORD>(strlen(text)),&written,nullptr);FlushFileBuffers(file);CloseHandle(file);
}
static uiRetention::Retention retention; // only the trap touches it; marking passes do not overlap
static GameState lastState{0xffffffff,0xffffffff,0xff,0xff};
static LONG lastLeave=-2;
static volatile LONG releasedAtPass=0;
using LeavingCall=LONG(WINAPI*)();
static LeavingCall volatile leaving=nullptr;
// Resolved on status requests (never inside the trap, which runs on the game thread): the completion helper is armed
// after this one, so the launcher asks again once it is loaded.
static void findLeaving(){if(!leaving)if(auto module=GetModuleHandleW(L"h5sololauncher.CampaignCompletion.dll"))leaving=reinterpret_cast<LeavingCall>(GetProcAddress(module,"H5CompletionLeaving"));}
static bool version(uint32_t gid,uint64_t asset,uint64_t checksum){for(const auto& item:versions)if(item.gid==gid && item.key.asset==asset && item.key.checksum==checksum)return true;return false;}
static bool valid(menuAssets::Root& entry){
    auto record=reinterpret_cast<unsigned char*>(entry.record);if(*reinterpret_cast<uint32_t*>(record)!=entry.handle || *reinterpret_cast<uint64_t*>(record+8)!=0 || *reinterpret_cast<uint64_t*>(record+16)!=entry.proof.key.asset || *reinterpret_cast<uint32_t*>(record+76)!=entry.proof.gid)return false;
    auto root=*reinterpret_cast<uint64_t*>(record+40);auto checksum=*reinterpret_cast<uint64_t*>(record+24);if(root<0x10000 || *reinterpret_cast<uint32_t*>(root+8)!=entry.proof.gid || *reinterpret_cast<uint32_t*>(root+12)!=entry.handle)return false;
    if(root!=entry.root || checksum!=entry.proof.key.checksum){if(*reinterpret_cast<uint64_t*>(root)!=unicodeType || !version(entry.proof.gid,entry.proof.key.asset,entry.proof.key.checksum) || !version(entry.proof.gid,entry.proof.key.asset,checksum))return false;entry.root=root;entry.proof.key.checksum=checksum;InterlockedIncrement(&rebound);}
    return true;
}
static LONG CALLBACK trap(EXCEPTION_POINTERS* exception){
    if(exception->ExceptionRecord->ExceptionCode!=EXCEPTION_BREAKPOINT || reinterpret_cast<uint64_t>(exception->ExceptionRecord->ExceptionAddress)!=base+0x29eecbc)return EXCEPTION_CONTINUE_SEARCH;
    if(armed){auto hit=static_cast<uint32_t>(InterlockedIncrement(&hits));uint32_t kept=0;
        auto state=(options&(optionDiagnose|optionRelease))?gameState():GameState{};
        auto leave=leaving?leaving():-1;auto wasReleased=retention.released;auto keep=retention.keep(state,(options&optionRelease)!=0,leave>0);
        if(!wasReleased && retention.released)InterlockedExchange(&releasedAtPass,static_cast<LONG>(hit));
        // After the release the native cache owns these assets again; nothing here touches them.
        if(keep){
            __try{for(auto& entry:entries){if(!valid(entry)){InterlockedIncrement(&rejected);continue;}auto flags=reinterpret_cast<uint16_t*>(entry.record+80);if((*flags&0xa000)==0xa000){*flags&=0x7fff;kept++;}}}
            __except(EXCEPTION_EXECUTE_HANDLER){InterlockedExchange(&fault,1);}
        }
        if((options&optionDiagnose) && (!(state==lastState) || retention.released!=wasReleased || leave!=lastLeave)){
            lastLeave=leave;
            lastState=state;char line[220];
            _snprintf_s(line,_TRUNCATE,"%llu pass=%u thread=%lu map=%08x mode=%u active=%u flag=%u kept=%u rejected=%ld leave=%ld%s\r\n",GetTickCount64(),hit,GetCurrentThreadId(),
                state.map,state.mode,state.active,state.flag,kept,static_cast<long>(rejected),static_cast<long>(leave),retention.released!=wasReleased?" RELEASED":"");
            appendLine(line);
        }
    }
    // Native cache marking has just completed. Preserve the original epilogue.
    exception->ContextRecord->Rbx=*reinterpret_cast<uint64_t*>(exception->ContextRecord->Rsp+0x58);exception->ContextRecord->Rip=base+0x29eecbc+5;return EXCEPTION_CONTINUE_EXECUTION;
}
static void load(const Request& request){
    auto file=CreateFileW(request.configuration,GENERIC_READ,FILE_SHARE_READ,nullptr,OPEN_EXISTING,FILE_FLAG_OPEN_REPARSE_POINT,nullptr);require(file!=INVALID_HANDLE_VALUE,"Forge cannot read the native menu retention configuration.");
    LARGE_INTEGER size{};BY_HANDLE_FILE_INFORMATION info{};bool ok=GetFileSizeEx(file,&size) && size.QuadPart>0 && size.QuadPart<512*1024 && GetFileInformationByHandle(file,&info) && !(info.dwFileAttributes&(FILE_ATTRIBUTE_REPARSE_POINT|FILE_ATTRIBUTE_DIRECTORY));
    std::vector<unsigned char> data(ok?static_cast<size_t>(size.QuadPart):0);DWORD read=0;if(ok)ok=ReadFile(file,data.data(),static_cast<DWORD>(data.size()),&read,nullptr) && read==data.size();CloseHandle(file);require(ok && sha(data.data(),data.size())==request.sha256,"The native menu retention configuration changed or is damaged.");
    content::Wire wire(data);require(wire.number<uint32_t>()==0x49553548 && wire.number<uint32_t>()==1 && wire.string()=="Microsoft.Halo5Forge_1.194.6192.2_x64__8wekyb3d8bbwe","The native menu retention configuration is incompatible.");
    auto count=wire.number<uint32_t>();require(count>0 && count<=4096,"The native menu retention set exceeds its supported size.");auto roots=menuAssets::find(base);std::set<uint32_t> seen;
    auto proof=[&](){return menuAssets::Proof{wire.number<uint32_t>(),{wire.number<uint64_t>(),wire.number<uint64_t>()}};};
    for(unsigned i=0;i<count;++i){auto identity=proof();require(seen.insert(identity.gid).second,"A native menu asset is listed twice.");auto entry=menuAssets::resolve(roots,identity);require(value<uint64_t>(entry.record+8)==0,"A native menu asset is being replaced. Restart Forge before preparing it.");entries.push_back(entry);}
    for(auto required:{0x43ecf1e4u,0xbb680c37u,0x407c17u,0x40c2c9u,0x5da21966u,0x357f0fecu,0x4435a884u,0xb719da90u})require(seen.count(required)!=0,"The prepared native menu closure is missing a required control.");
    count=wire.number<uint32_t>();require(count<=8192,"The native string version catalogue exceeds its supported size.");
    require(roots.count(0xd0942c43)!=0,"The campaign localization root is missing.");unicodeType=value<uint64_t>(roots.at(0xd0942c43).root);
    for(unsigned i=0;i<count;++i){auto item=proof();require(seen.count(item.gid)!=0 && item.gid!=0xd0942c43 && value<uint64_t>(roots.at(item.gid).root)==unicodeType,"A string version does not belong to an immutable retained dictionary.");versions.push_back(item);}
    require(wire.end(),"The native menu retention configuration contains trailing data.");
}
static void run(Request& request){
    require(request.magic==0x52553548 && request.version==1 && request.operation<=1,"The native UI request is incompatible.");auto currentBase=identity(request.creation);
    require(strnlen_s(request.sha256,65)==64 && wcsnlen_s(request.configuration,2048)<2048,"The native UI configuration path or digest is invalid.");
    if(creation)require(creation==request.creation && digest==request.sha256,"Another native menu closure already owns this Forge session.");
    if(request.operation==1){require(!attempted,"Native UI preparation was already attempted. Restart Forge before retrying.");
        require(request.padding[0]<=(optionDiagnose|optionRelease),"The native UI options are unsupported.");options=request.padding[0];base=currentBase;uiGuards(base);creation=request.creation;digest=request.sha256;attempted=true;load(request);
        handler=AddVectoredExceptionHandler(1,trap);require(handler!=nullptr,"Could not prepare native menu retention.");auto point=reinterpret_cast<volatile char*>(base+0x29eecbc);DWORD old=0,unused=0;
        require(VirtualProtect(const_cast<char*>(point),1,PAGE_EXECUTE_READWRITE,&old)!=0,"Could not prepare the native UI cache callback.");
        InterlockedExchange(&armed,1);auto changed=_InterlockedCompareExchange8(point,static_cast<char>(0xcc),0x48)==0x48;auto flushed=FlushInstructionCache(GetCurrentProcess(),const_cast<char*>(point),1);auto restored=VirtualProtect(const_cast<char*>(point),1,old,&unused);
        require(changed && flushed && restored,"Native UI cache retention could not be installed. Restart Forge.");
    }
    // Phase 3: retention was released after leaving the mission (rejections after that are expected).
    request.phase=armed?(releasedAtPass?3:1):attempted?2:0;request.retained=static_cast<uint32_t>(entries.size());request.rebound=rebound;request.rejected=rejected;
    findLeaving();
    if(options){char text[200];_snprintf_s(text,_TRUNCATE,"ui options=%u passes=%ld released_at=%ld map=%08x mode=%u leave=%ld",options,static_cast<long>(hits),static_cast<long>(releasedAtPass),lastState.map,lastState.mode,leaving?static_cast<long>(leaving()):-1L);strcpy_s(request.message,text);}
    if(fault){request.status=ERROR_INVALID_STATE;strcpy_s(request.message,"A native menu asset changed during campaign loading. Copy the launch details.");}
}
}
extern "C" __declspec(dllexport) DWORD WINAPI H5Ui(h5runtime::campaignUi::Request* request){using namespace h5runtime::campaignUi;
    if(!request)return ERROR_INVALID_PARAMETER;AcquireSRWLockExclusive(&operationLock);request->status=0;request->message[0]=0;
    try{run(*request);}catch(const std::exception& error){request->status=ERROR_INVALID_STATE;strncpy_s(request->message,error.what(),_TRUNCATE);}catch(...){request->status=ERROR_UNHANDLED_EXCEPTION;}
    ReleaseSRWLockExclusive(&operationLock);return request->status;
}
BOOL WINAPI DllMain(HINSTANCE instance,DWORD reason,LPVOID){if(reason==DLL_PROCESS_ATTACH)DisableThreadLibraryCalls(instance);return TRUE;}
