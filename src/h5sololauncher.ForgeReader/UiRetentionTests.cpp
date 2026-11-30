#ifdef NDEBUG
#undef NDEBUG
#endif
#include "UiRetention.h"
#include <cassert>
#include <cstdio>
#include <initializer_list>
using namespace h5runtime::uiRetention;
int main(){
    const GameState menu{0x100,0,0,0},loading{0x200,1,0,1},mission{0x200,1,1,1},next{0x300,1,0,1},back{0x100,0,0,0},unreadable{0xfffffffe,0,0,0};
    {   // Without the option nothing changes: the menus stay retained for the whole session.
        Retention r;for(auto s:{menu,loading,mission,back,menu})assert(r.keep(s,false));assert(!r.released);}
    {   // Main menu and mission load keep retaining (loading needs it); leaving campaign mode releases once, for good.
        Retention r;assert(r.keep(menu,true));assert(r.keep(loading,true));assert(r.keep(mission,true));
        assert(r.keep(next,true)); // a mission transition keeps mode 1
        assert(!r.keep(back,true));assert(r.released);assert(!r.keep(loading,true));assert(!r.keep(mission,true));}
    {   // A state the trap cannot read never releases.
        Retention r;assert(r.keep(mission,true));assert(r.keep(unreadable,true));assert(r.keep(GameState{0xfffffffc,0,0,0},true));assert(!r.released);}
    {   // Leaving mode 1 before any campaign was active (title, Solo menu) keeps retaining.
        Retention r;assert(r.keep(loading,true));assert(r.keep(menu,true));assert(!r.released);}
    {   // 26/11 in game: abandoning still reported campaign mode on a campaign map. The completion helper's native
        // "return to main menu" signal releases anyway; mission transitions send no signal.
        Retention r;assert(r.keep(mission,true,false));assert(r.keep(next,true,false));assert(!r.keep(next,true,true));assert(r.released);assert(!r.keep(menu,true,false));}
    {   // The signal never releases without the option, and works even if the trap never read a campaign state.
        Retention r;assert(r.keep(mission,false,true));assert(!r.released);Retention s;assert(!s.keep(unreadable,true,true));assert(s.released);}
    {   // 29/11 in game: the leave pass still reads the campaign state and comes before the leave signal, but Forge's
        // status line already says it is loading the main menu. That releases once a campaign was seen.
        Retention r;assert(r.keep(menu,true,false,false));assert(r.keep(mission,true,false,false));
        assert(!r.keep(mission,true,false,true));assert(r.released);assert(!r.keep(menu,true,false,false));}
    {   // The main menu loading before any campaign (or without the option) never releases.
        Retention r;assert(r.keep(menu,true,false,true));assert(!r.released);Retention s;assert(s.keep(mission,false,false,true));assert(!s.released);}
    assert(loadingMainMenu("loading levels\\ui\\mainmenu\\mainmenu"));
    assert(loadingMainMenu("loading Levels/UI/MainMenu/MainMenu"));
    assert(loadingMainMenu("loading any\\levels\\ui\\mainmenu\\mainmenu"));
    assert(!loadingMainMenu("loaded levels\\ui\\mainmenu\\mainmenu"));
    assert(!loadingMainMenu("load-failed levels\\ui\\mainmenu\\mainmenu"));
    assert(!loadingMainMenu("loading levels\\campaignworld\\w1_meridian\\w1_meridian"));
    assert(!loadingMainMenu("loading xlevels\\ui\\mainmenu\\mainmenu"));
    assert(!loadingMainMenu("loading levels\\ui\\mainmenu\\mainmenu2"));
    assert(!loadingMainMenu("loading "));assert(!loadingMainMenu(""));assert(!loadingMainMenu(nullptr));
    // v4: main_game_change's next options decide it. Front end (4) from a campaign returns; another campaign game,
    // missing/unreadable options, or a change requested from the menu do not.
    assert(returnsToFrontEnd(mission,4,false));assert(returnsToFrontEnd(mission,4,true));
    assert(!returnsToFrontEnd(mission,1,true));assert(!returnsToFrontEnd(mission,0xfffffffe,true));assert(!returnsToFrontEnd(mission,0xfffffffc,true));
    assert(!returnsToFrontEnd(menu,4,true));assert(!returnsToFrontEnd(menu,1,false));
    assert(returnsToFrontEnd(unreadable,4,true));assert(!returnsToFrontEnd(unreadable,4,false));
    assert(!(menu==mission) && menu==back);
    puts("PASS: H5-014 retention release only after leaving an active campaign, never on unreadable states.");
}
