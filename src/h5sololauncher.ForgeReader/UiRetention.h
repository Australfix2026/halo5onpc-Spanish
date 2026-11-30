#pragma once
#include <cstdint>

// H5-014: when to stop retaining the campaign menus. Pure logic, tested in UiRetentionTests.
namespace h5runtime::uiRetention {
// Same fields CompletionLifecycle reads on the game thread: map +0x3603c, and campaign() = mode(+8)==1 && +0x56748 && +1.
// Maps 0xfffffffc..0xffffffff mark a state that could not be read on the calling thread.
struct GameState{uint32_t map,mode;uint8_t active,flag;
    bool readable()const{return map<0xfffffff0u;}
    bool campaign()const{return mode==1 && active && flag;}
    bool operator==(const GameState& o)const{return map==o.map && mode==o.mode && active==o.active && flag==o.flag;}};
// Decides, once per cache-marking pass, whether to keep retaining. Releases once, when the mission-completion helper
// reports Forge's native return to the main menu (leaving; the game state still says campaign at that point, seen in
// game 26/11), or as a fallback after a campaign was active and the game left campaign mode (mode != 1). Mission
// transitions keep mode 1 and send no leave signal; unreadable states never release. Released stays released.
// v3 (29/11, in game): the leave signal arrived after the cache-marking pass of the return, so the menus stayed retained
// and Forge hung on the main menu. Forge's own "map" status line already says "loading levels\ui\mainmenu\mainmenu" at
// that pass (main_game_change writes it before loading the new scenario), so that also releases, once a campaign was seen.
struct Retention{bool sawCampaign=false,released=false;
    bool keep(const GameState& s,bool release,bool leaving=false,bool menuLoading=false){
        if(released)return false;
        if(s.readable() && s.campaign())sawCampaign=true;
        if(release && (leaving || (sawCampaign && menuLoading) || (sawCampaign && s.readable() && s.mode!=1))){released=true;return false;}
        return true;
    }};
// v4: main_game_change receives the next game's options; their first dword is the game mode (1 = campaign, 4 = front
// end, as in the game state's mode). Leaving a campaign for anything but another campaign game is a return to the front
// end. Unreadable or missing options never count, and the current state must be a campaign (or, if the calling thread
// cannot read it, a campaign must already have been seen).
inline bool returnsToFrontEnd(const GameState& s,uint32_t nextMode,bool sawCampaign){
    if(nextMode==1 || nextMode>=0xfffffff0u)return false;
    return s.readable()?s.campaign():sawCampaign;
}
// True when Forge's "map" status line reports that the front-end scenario is being loaded ("loading <path>").
// Case-insensitive, accepts either slash. "loaded ..." (already there) and mission paths are false.
inline bool loadingMainMenu(const char* status){
    if(!status)return false;
    const char prefix[]="loading ",scenario[]="levels\\ui\\mainmenu\\mainmenu";
    for(unsigned i=0;i+1<sizeof(prefix);++i)if(status[i]!=prefix[i])return false;
    const char* path=status+sizeof(prefix)-1;unsigned length=0;while(length<512 && path[length])++length;
    const unsigned need=sizeof(scenario)-1;if(length<need)return false;
    const char* tail=path+length-need;
    if(length>need && tail[-1]!='\\' && tail[-1]!='/')return false;
    for(unsigned i=0;i<need;++i){char c=tail[i];if(c=='/')c='\\';else if(c>='A'&&c<='Z')c=static_cast<char>(c+32);if(c!=scenario[i])return false;}
    return true;
}
}
