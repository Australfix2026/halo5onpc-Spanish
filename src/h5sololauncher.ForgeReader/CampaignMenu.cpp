#include "MenuAssets.h"
#include "MenuState.h"
#include "SoloEntrySource.h"

namespace h5runtime::campaignMenu {
struct Request{uint32_t magic,version,operation,status;uint64_t creation;uint32_t phase,completed,reserved[2];char message[512];wchar_t configuration[2048];char sha256[65];unsigned char padding[7];};
static_assert(sizeof(Request)==4720);
struct Fix{int32_t offset,target,length;};
struct Ref{int32_t block,offset,nameLength,optional;menuAssets::Proof proof;};
struct Host{uint32_t role;menuAssets::Proof proof;uint32_t rootSize;std::vector<unsigned char> expected;std::vector<std::vector<unsigned char>> blocks;std::vector<Fix> fixes;std::vector<Ref> refs;};
struct Change{uint64_t address;std::vector<unsigned char> before,after;};
static std::vector<Host> hosts;
static std::vector<Change> changes;
static std::vector<void*> allocations;
static uint64_t base=0,creation=0,began=0,stable=0;
static std::string configDigest;
static Menu menu{};
static volatile LONG phase=0;
static unsigned soloPhase=0,reposts=0;
static uint64_t settled=0,lastPost=0,soloBegan=0; // menu steady since / last event posted / automatic Solo started
static const char* menuName(uint32_t name){return name==nameId("main_menu")?"main_menu":name==nameId("off")?"off":name==nameId("theater_lobby")?"theater_lobby":name?"other":"none";}
static uint64_t soloRoot=0,soloOriginal=0,soloReplacement=0,soloStable=0;
static uint32_t soloOriginalSize=0,soloReplacementSize=0;
static char failure[512]{};
static SRWLOCK operationLock=SRWLOCK_INIT;
static menuAssets::Proof proof(content::Wire& wire){return{wire.number<uint32_t>(),{wire.number<uint64_t>(),wire.number<uint64_t>()}};}
static void parse(const std::vector<unsigned char>& bytes) {
    content::Wire wire(bytes);require(wire.number<uint32_t>()==0x4e4d3548 && wire.number<uint32_t>()==1,"The campaign menu configuration format differs.");
    require(wire.string()=="Microsoft.Halo5Forge_1.194.6192.2_x64__8wekyb3d8bbwe" && wire.string()=="deploy/pc/levels/h5solo-menu.module","The menu configuration belongs to another package or module.");
    require(wire.number<uint32_t>()==5,"The campaign menu picture set is incomplete.");std::set<uint32_t> seen;const std::set<uint32_t> expected{0xd9489f7b,0xf87213af,0x2574a4ba,0xacd901b4,0x37c51ddd};
    for(unsigned i=0;i<5;++i){auto identity=proof(wire);auto name=wire.string();require(expected.count(identity.gid) && seen.insert(identity.gid).second && name.size()<260,"The menu contains an unsupported picture.");menuAssets::pictures.push_back({identity,name});}
    require(wire.number<uint32_t>()==8,"The campaign menu component set is incomplete.");
    const uint32_t gids[]={0x24a4f,0x24a4e,0xb719da90,0x4435a884,0xd0942c43,0xcc77d593,0xbca20cd8,0xa5832ad9};
    for(unsigned i=0;i<8;++i){Host host;host.role=wire.number<uint32_t>();host.proof=proof(wire);host.rootSize=wire.number<uint32_t>();
        require(host.role==i && host.proof.gid==gids[i] && host.rootSize>=48 && host.rootSize<=4096,"A campaign menu host has an unsupported identity or layout.");
        host.expected=wire.blob(4*1024*1024);auto count=wire.number<uint32_t>();require(count<=32,"A campaign menu host has too many blocks.");
        for(unsigned j=0;j<count;++j)host.blocks.push_back(wire.blob(4*1024*1024));
        require(i==5?host.blocks.empty():!host.blocks.empty() && host.blocks[0].size()==host.rootSize,"A campaign menu root layout differs.");
        count=wire.number<uint32_t>();require(count<=32,"A campaign menu host has too many pointers.");
        for(unsigned j=0;j<count;++j){Fix fix{wire.number<int32_t>(),wire.number<int32_t>(),wire.number<int32_t>()};require(fix.offset>=16 && fix.offset+28<=static_cast<int>(host.rootSize) && fix.target>=-1 && fix.target<static_cast<int>(host.blocks.size()) && (fix.length==-1 || fix.length==fix.offset+24),"A menu pointer lies outside its root.");host.fixes.push_back(fix);}
        count=wire.number<uint32_t>();require(count<=128,"A campaign menu host has too many references.");
        for(unsigned j=0;j<count;++j){Ref ref{wire.number<int32_t>(),wire.number<int32_t>(),wire.number<int32_t>(),wire.number<int32_t>(),proof(wire)};require(ref.block>=0 && ref.block<static_cast<int>(host.blocks.size()) && ref.offset>=0 && ref.offset+32<=static_cast<int>(host.blocks[ref.block].size()) && ref.nameLength>=0 && ref.nameLength<2048 && (ref.optional==0 || ref.optional==1),"A menu reference lies outside its block.");host.refs.push_back(ref);}
        hosts.push_back(std::move(host));
    }
    require(wire.end(),"The campaign menu configuration contains trailing data.");
}
static uint64_t allocate(size_t size){require(size>0 && size<=8*1024*1024,"A campaign menu allocation exceeds its limit.");auto block=VirtualAlloc(nullptr,size,MEM_RESERVE|MEM_COMMIT,PAGE_READWRITE);require(block!=nullptr,"Could not allocate the campaign menu.");allocations.push_back(block);return reinterpret_cast<uint64_t>(block);}
template<class T>static void put(std::vector<unsigned char>& bytes,size_t at,T value){require(at<=bytes.size() && sizeof(T)<=bytes.size()-at,"A campaign menu field exceeds its block.");memcpy(bytes.data()+at,&value,sizeof(value));}
// H5-014 option B: changes published before the player left a mission. Live test 29/11: Forge keeps our menu hosts in
// place (root at the same address, still holding our bytes) while the Forge assets their blocks point at are reloaded
// with new handles. Such a host is rebuilt from the original bytes saved at Play, so every reference is resolved again,
// and published over our previous bytes.
static std::vector<Change> previous;
static volatile LONG rearms=0;
static bool rearming=false;
static std::map<uint64_t,std::vector<unsigned char>> originalRoots; // Forge's own bytes of each host root we changed
static const Change* keptInPlace(uint64_t root,size_t size){
    if(!originalRoots.count(root))return nullptr;
    for(const auto& old:previous)if(old.address==root && old.after.size()==size && bytes(root,size)==old.after)return &old;
    return nullptr;
}
static void prepare(bool rearm=false) {
    auto roots=menuAssets::find(base);changes.clear();
    for(auto& host:hosts){auto live=menuAssets::resolve(roots,host.proof);if(host.role==5)continue;
        auto kept=rearm?keptInPlace(live.root,host.rootSize):nullptr;
        // old = Forge's own root bytes (saved at Play for a kept host); current = what publication must find there.
        auto old=kept?originalRoots.at(live.root):bytes(live.root,host.rootSize);auto current=kept?kept->after:old;
        if(!kept)originalRoots[live.root]=old;
        auto blocks=host.blocks;std::vector<uint64_t> addresses{live.root};
        for(unsigned i=1;i<blocks.size();++i)addresses.push_back(blocks[i].empty()?0:allocate(blocks[i].size()));
        if(host.role<=1){auto offset=host.role==0?20u:160u;uint64_t pointer=0;uint32_t length=0;memcpy(&pointer,old.data()+offset,8);memcpy(&length,old.data()+offset+24,4);require(length==host.expected.size() && bytes(pointer,length)==host.expected,"The native main menu source has already changed.");blocks[0]=old;}
        else memcpy(blocks[0].data(),old.data(),host.role==4?16:20);
        for(auto fix:host.fixes){put<uint64_t>(blocks[0],fix.offset,fix.target<0?0:addresses[fix.target]);memcpy(blocks[0].data()+fix.offset+8,old.data()+fix.offset+8,8);if(fix.length>=0)put<uint32_t>(blocks[0],fix.length,fix.target<0?0:static_cast<uint32_t>(blocks[fix.target].size()));}
        for(auto ref:host.refs){auto& block=blocks[ref.block];put<uint64_t>(block,ref.offset,base+0x3308818);put<uint32_t>(block,ref.offset+8,ref.nameLength);
            if(ref.optional)put<uint32_t>(block,ref.offset+28,0xffffffff);
            else{auto target=menuAssets::resolve(roots,ref.proof);put<uint64_t>(block,ref.offset+16,target.proof.key.asset);put<uint32_t>(block,ref.offset+28,target.handle);}
        }
        for(unsigned i=1;i<blocks.size();++i)if(!blocks[i].empty())memcpy(reinterpret_cast<void*>(addresses[i]),blocks[i].data(),blocks[i].size());
        changes.push_back({live.root,std::move(current),std::move(blocks[0])});
    }
    auto nodes=value<uint64_t>(menu.definition+8);auto count=value<uint32_t>(menu.definition+24);require(count>0 && count<128,"The native menu node list differs.");unsigned matched=0;
    for(unsigned i=0;i<count;++i){auto node=nodes+i*156;if(value<uint32_t>(node)!=nameId("any"))continue;auto transitions=value<uint64_t>(node+8);auto number=value<uint32_t>(node+24);require(number<256,"The native menu event list differs.");
        for(unsigned j=0;j<number;++j){auto at=transitions+j*108;
            if(rearm && value<uint32_t>(at)==nameId("goto_campaign_solo") && value<uint32_t>(at+4)==nameId("theater_lobby")){auto same=bytes(at,4);changes.push_back({at,same,same});++matched;continue;}
            if(value<uint32_t>(at)!=nameId("goto_theater"))continue;require(value<uint32_t>(at+4)==nameId("theater_lobby"),"The native campaign host transition differs.");auto original=bytes(at,4);auto replacement=original;put<uint32_t>(replacement,0,nameId("goto_campaign_solo"));changes.push_back({at,original,replacement});++matched;}}
    require(matched==1,"The native campaign menu event is missing or ambiguous.");
}
static void post(const char* event,uint32_t expected) {
    menuGuards(base);auto now=inspectMenu(base);require(now.receiver==menu.receiver && now.definition==menu.definition && now.name==expected,"Forge's menu changed during campaign menu setup.");
    uint32_t arguments[64]{};arguments[0]=nameId(event);reinterpret_cast<void(__fastcall*)(uint64_t,const void*,uint64_t)>(base+0x1e064f0)(now.bus,arguments,now.receiver);
}
static void backgroundCaught(){try{
        // Live test 29/11: requesting the pictures again after a return closed Forge ("Resource request failed!"): the
        // menu module they come from is no longer registered. CampaignUi now keeps them resident through the return;
        // if they are gone anyway, stop here so the launcher closes Forge cleanly instead.
        if(rearming){menuGuards(base);require(menuAssets::picturesLive(base),"The campaign menu pictures were unloaded after the mission.");prepare(true);}
        else{menuAssets::load(base);prepare();}
        InterlockedExchange(&phase,2);}catch(const std::exception& error){strncpy_s(failure,error.what(),_TRUNCATE);InterlockedExchange(&phase,6);}catch(...){strcpy_s(failure,"Campaign menu preparation failed. Restart Forge.");InterlockedExchange(&phase,6);}}
static DWORD WINAPI background(void*){__try{backgroundCaught();}__except(EXCEPTION_EXECUTE_HANDLER){strcpy_s(failure,"A native fault interrupted campaign menu preparation. Restart Forge.");InterlockedExchange(&phase,6);}return 0;}
// Diagnostics for H5-014 option B (read-only). hosts: one letter per host with a change (P = our bytes in place,
// V = Forge's original bytes again, M = Forge moved the asset, X = missing, O = something else); pictures: 1 when all
// five are live; transition: P/V/O for the Theater -> campaign Solo event; menu name, screen and owner.
static void describe(char* out,size_t size){
    std::string hostsText;
    try{auto roots=menuAssets::find(base);size_t index=0;
        for(const auto& host:hosts){if(host.role==5)continue;char letter='O';
            auto found=roots.find(host.proof.gid);const Change* change=index<changes.size()?&changes[index]:nullptr;++index;
            if(found==roots.end())letter='X';
            else if(!change || found->second.root!=change->address)letter='M';
            else{auto now=bytes(change->address,change->after.size());letter=now==change->after?'P':now==change->before?'V':'O';}
            hostsText+=letter;}}
    catch(const std::exception&){hostsText="?";} // the asset pool can be mid-change while a menu loads
    char transition='?';if(!changes.empty()){const auto& last=changes.back();if(last.before.size()==4){uint32_t now=0;if(read(last.address,&now,4))transition=now==nameId("goto_campaign_solo")?'P':now==nameId("goto_theater")?'V':'O';}}
    bool pictures=false;try{pictures=menuAssets::picturesLive(base);}catch(...){}
    Menu now{};try{now=inspectMenu(base);}catch(...){}
    const char* name=menuName(now.name);
    _snprintf_s(out,size,_TRUNCATE,"menu phase=%ld solo=%u rearms=%ld hosts=%s pictures=%d transition=%c menu=%s screen=%d owner=%s definition=%s",
        static_cast<long>(phase),soloPhase,static_cast<long>(rearms),hostsText.c_str(),pictures?1:0,transition,name,now.screen?1:0,
        now.receiver==menu.receiver?"same":"new",now.definition==menu.definition?"same":"new");
}
static void run(Request& request) {
    require(request.magic==0x554d3548 && request.version==1 && request.operation<=5,"The campaign menu request is incompatible.");auto currentBase=identity(request.creation);
    require(strnlen_s(request.sha256,65)==64,"The menu configuration digest is invalid.");
    if(creation)require(creation==request.creation && configDigest==request.sha256,"Another campaign menu has already been prepared in this Forge session.");
    if(request.operation==1){require(phase==0 && content::phase==4,"Activate campaign content before preparing its menu.");
        require(wcsnlen_s(request.configuration,2048)<2048,"The menu configuration path is too long.");auto file=CreateFileW(request.configuration,GENERIC_READ,FILE_SHARE_READ,nullptr,OPEN_EXISTING,FILE_FLAG_OPEN_REPARSE_POINT,nullptr);require(file!=INVALID_HANDLE_VALUE,"Forge cannot open the campaign menu configuration.");
        LARGE_INTEGER size{};BY_HANDLE_FILE_INFORMATION info{};bool ok=GetFileSizeEx(file,&size) && size.QuadPart>0 && size.QuadPart<16*1024*1024 && GetFileInformationByHandle(file,&info) && !(info.dwFileAttributes&(FILE_ATTRIBUTE_DIRECTORY|FILE_ATTRIBUTE_REPARSE_POINT));std::vector<unsigned char> data(ok?static_cast<size_t>(size.QuadPart):0);DWORD read=0;if(ok)ok=ReadFile(file,data.data(),static_cast<DWORD>(data.size()),&read,nullptr) && read==data.size();CloseHandle(file);require(ok && sha(data.data(),data.size())==request.sha256,"The campaign menu configuration changed or is damaged.");
        menu=inspectMenu(currentBase);require(menu.name==nameId("main_menu") && menu.screen,"Automatic campaign menu setup requires the main menu.");
        creation=request.creation;base=currentBase;configDigest=request.sha256;InterlockedExchange(&phase,1);parse(data);menuGuards(base);began=GetTickCount64();
        auto thread=CreateThread(nullptr,0,background,nullptr,0,nullptr);require(thread!=nullptr,"Could not start campaign menu preparation.");CloseHandle(thread);
    }
    // H5-014 option B. Operation 4: Forge went back to its main menu after a mission and reloaded it without the campaign
    // changes; prepare them again on the live menu (pictures, hosts, transition) and let operations 2 and 3 publish them
    // and open Solo exactly as on Play. Operation 5: describe what the live menu still carries (diagnostics only).
    if(request.operation==4){require(creation && phase==5,"The campaign menu was not ready before the mission. Close Forge and use Play again.");
        auto current=inspectMenu(base);require(current.name==nameId("main_menu") && current.screen,"Repairing the campaign menu requires Forge's main menu.");
        previous=changes;changes.clear();menu=current;stable=0;settled=0;lastPost=0;reposts=0;soloBegan=0;soloPhase=0;soloRoot=soloOriginal=soloReplacement=soloStable=0;soloOriginalSize=soloReplacementSize=0;failure[0]=0;
        rearming=true;InterlockedIncrement(&rearms);began=GetTickCount64();InterlockedExchange(&phase,1);
        auto thread=CreateThread(nullptr,0,background,nullptr,0,nullptr);if(!thread){InterlockedExchange(&phase,5);throw std::runtime_error("Could not start repairing the campaign menu.");}CloseHandle(thread);
    }
    if(request.operation==5){require(creation!=0,"The campaign menu was never prepared in this Forge session.");describe(request.message,sizeof(request.message));}
    // Publication (op 2) and automatic Solo (op 3) post native menu events. Fix for the intermittent "did not finish"
    // timeouts at Play (29/11, twice): an event posted while the main menu is still settling (right after the title
    // screen) can be lost, which left the menu switched off and Forge looking frozen. Now each post waits for the menu
    // to be steady, a lost event is posted again (up to three times), the timeout names the state it was stuck in, and
    // a timeout puts Forge's own main menu back on screen.
    if(request.operation==2){auto current=inspectMenu(base);auto now=GetTickCount64();
        if(phase==2){
            if(current.name==nameId("main_menu") && current.screen){if(!settled)settled=now;
                if(now-settled>=1500){post("goto_main_menu_off",nameId("main_menu"));InterlockedExchange(&phase,3);began=lastPost=now;reposts=0;settled=0;}}
            else settled=0;
        }
        else if(phase==3 && current.name==nameId("off") && !current.screen){
            require(current.receiver==menu.receiver && current.definition==menu.definition,"The menu owner changed before publication.");
            for(const auto& change:changes)require(bytes(change.address,change.before.size())==change.before,"A campaign menu host changed before publication.");
            for(const auto& change:changes)memcpy(reinterpret_cast<void*>(change.address),change.after.data(),change.after.size());
            InterlockedExchange(&phase,4);post("goto_main_menu",nameId("off"));lastPost=now;reposts=0;
        }else if(phase==3 && current.name==nameId("main_menu") && current.screen && now-lastPost>=8000 && reposts<3){try{post("goto_main_menu_off",nameId("main_menu"));++reposts;}catch(const std::exception&){}lastPost=now;}
        else if(phase==4 && current.name==nameId("main_menu") && current.screen){if(!stable)stable=now;if(now-stable>=1000)InterlockedExchange(&phase,5);}
        else if(phase==4 && current.name==nameId("off") && !current.screen && now-lastPost>=8000 && reposts<3){try{post("goto_main_menu",nameId("off"));++reposts;}catch(const std::exception&){}lastPost=now;stable=0;}
        else stable=0;
        if(phase>=2 && phase<5 && now-began>60000){
            char text[200];_snprintf_s(text,_TRUNCATE,"Forge did not finish refreshing its campaign menu (step %ld, menu %s, screen %d, retries %u). Restart Forge.",static_cast<long>(phase),menuName(current.name),current.screen?1:0,reposts);
            if(current.name==nameId("off") && !current.screen){try{post("goto_main_menu",nameId("off"));}catch(...){}} // leave Forge usable
            throw std::runtime_error(text);
        }
    }
    if(request.operation==3){require(phase==5,"Finish campaign menu preparation before opening Solo.");auto current=inspectMenu(base);auto now=GetTickCount64();
        auto onMain=current.name==nameId("main_menu") && current.screen,isOff=current.name==nameId("off") && !current.screen;
        auto inSolo=current.name==nameId("theater_lobby") && current.screen;
        if(soloPhase==0){
            if(!soloBegan)soloBegan=now;
            if(onMain){if(!settled)settled=now;}else settled=0;
            if(onMain && now-settled>=1000){settled=0;
                auto roots=menuAssets::find(base);soloRoot=menuAssets::resolve(roots,hosts[1].proof).root;
                soloOriginal=value<uint64_t>(soloRoot+160);soloOriginalSize=value<uint32_t>(soloRoot+184);
                auto original=bytes(soloOriginal,soloOriginalSize);auto prepared=soloEntrySource(original);
                soloReplacement=allocate(prepared.size());soloReplacementSize=static_cast<uint32_t>(prepared.size());
                memcpy(reinterpret_cast<void*>(soloReplacement),prepared.data(),prepared.size());
                soloPhase=1;began=lastPost=now;reposts=0;post("goto_main_menu_off",nameId("main_menu"));
            }else require(now-soloBegan<10000,"Automatic Solo entry requires the main menu.");
        }else if(soloPhase==1 && isOff){
            require(current.receiver==menu.receiver && current.definition==menu.definition && value<uint64_t>(soloRoot+160)==soloOriginal && value<uint32_t>(soloRoot+184)==soloOriginalSize,"The main menu changed before automatic Solo entry.");
            *reinterpret_cast<uint64_t*>(soloRoot+160)=soloReplacement;*reinterpret_cast<uint32_t*>(soloRoot+184)=soloReplacementSize;
            soloPhase=2;post("goto_main_menu",nameId("off"));lastPost=now;reposts=0;
        }else if(soloPhase==4 && isOff){soloPhase=2;post("goto_main_menu",nameId("off"));lastPost=now;} // retry cycle, Solo source still replaced
        else if(soloPhase==2 && inSolo){
            if(!soloStable)soloStable=now;
            if(now-soloStable>=1500){
                require(value<uint64_t>(soloRoot+160)==soloReplacement && value<uint32_t>(soloRoot+184)==soloReplacementSize,"The automatic Solo source changed before restoration.");
                *reinterpret_cast<uint64_t*>(soloRoot+160)=soloOriginal;*reinterpret_cast<uint32_t*>(soloRoot+184)=soloOriginalSize;soloPhase=3;
            }
        }else{soloStable=0;
            // A lost event: the menu is still exactly where it was when the event was posted. Post it again. The main
            // menu showing after "goto_main_menu" is NOT a lost event (Forge passes through it on the way to Solo, and
            // took over 8 s on 29/11), so it is left alone. A menu that moves while posting is not an error here.
            if(now-lastPost>=8000 && reposts<3){
                try{
                    if(soloPhase==1 && onMain){post("goto_main_menu_off",nameId("main_menu"));lastPost=now;++reposts;}
                    else if((soloPhase==2 || soloPhase==4) && isOff){post("goto_main_menu",nameId("off"));soloPhase=2;lastPost=now;++reposts;}
                }catch(const std::exception&){lastPost=now;}
            }
        }
        if(soloPhase==3)request.reserved[0]=1;
        else if(soloPhase && now-began>=60000){
            // Give the player Forge's own Solo source and menu back before reporting.
            if(soloRoot && value<uint64_t>(soloRoot+160)==soloReplacement){*reinterpret_cast<uint64_t*>(soloRoot+160)=soloOriginal;*reinterpret_cast<uint32_t*>(soloRoot+184)=soloOriginalSize;}
            if(isOff){try{post("goto_main_menu",nameId("off"));}catch(...){}}
            char text[200];_snprintf_s(text,_TRUNCATE,"Forge did not finish opening Solo (step %u, menu %s, screen %d, retries %u). Open Solo yourself.",soloPhase,menuName(current.name),current.screen?1:0,reposts);
            soloPhase=0;soloBegan=0;throw std::runtime_error(text);
        }
    }
    request.phase=static_cast<uint32_t>(InterlockedCompareExchange(&phase,0,0));request.completed=request.phase==5?8:0;
    if(request.operation==0)request.reserved[0]=soloPhase==3?1:0;
    if(request.phase==6){request.status=ERROR_INVALID_STATE;strncpy_s(request.message,failure,_TRUNCATE);}
}
}
extern "C" __declspec(dllexport) DWORD WINAPI H5Menu(h5runtime::campaignMenu::Request* request){
    using namespace h5runtime::campaignMenu;if(!request)return ERROR_INVALID_PARAMETER;AcquireSRWLockExclusive(&operationLock);request->status=0;request->message[0]=0;
    // Opening Solo (3) and the read-only description (5) can fail without spoiling a published campaign menu, so a later
    // repair after a mission (4) is still possible.
    auto spoils=request->operation!=3 && request->operation!=5;
    try{run(*request);}catch(const std::exception& error){request->status=ERROR_INVALID_STATE;strncpy_s(request->message,error.what(),_TRUNCATE);if(creation && spoils){strncpy_s(failure,error.what(),_TRUNCATE);InterlockedExchange(&phase,6);}}catch(...){request->status=ERROR_UNHANDLED_EXCEPTION;if(spoils)InterlockedExchange(&phase,6);}
    ReleaseSRWLockExclusive(&operationLock);return request->status;
}
