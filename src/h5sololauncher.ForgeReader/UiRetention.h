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
struct Retention{bool sawCampaign=false,released=false;
    bool keep(const GameState& s,bool release,bool leaving=false){
        if(released)return false;
        if(s.readable() && s.campaign())sawCampaign=true;
        if(release && (leaving || (sawCampaign && s.readable() && s.mode!=1))){released=true;return false;}
        return true;
    }};
}
