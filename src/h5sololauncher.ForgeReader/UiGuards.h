#pragma once
#include "RuntimeSupport.h"
namespace h5runtime {
inline void uiGuards(uint64_t base) {
    code(base,0x29eecbc,16,"0E4ED4664B79E022BDFF522C01E1D7A977BAECD74A2601C36C4BFE6006EC9A59");
    code(base,0xacf270,16,"60572FD0F26C522E5C153BD93DF8C5A7CCF3767382B0F43F610407E48A62B562"); // main_game_change (H5-014 v4)
}
}
