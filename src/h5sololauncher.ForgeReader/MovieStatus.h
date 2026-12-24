#pragma once
#include <cstdint>
#include <cstdio>
#include <cstring>

// H5-028: when the movie helper fails (phase 3) its message replaced the whole status, and the worker does not read
// the clock/viewport fields of a failed call, so the cause of an intermittent clock failure was lost. The failure
// text now ends with the clock and viewport codes and the voice diagnosis. The failure text is cut first so the
// codes and the diagnosis stay whole.
namespace h5runtime::movie::status {
inline void failure(char* out,size_t size,const char* reason,uint32_t clockCode,uint32_t viewportCode,const char* audio){
    if(!out || !size)return;out[0]=0;
    if(!reason)reason="";if(!audio)audio="";
    char tail[400];_snprintf_s(tail,_TRUNCATE,"; clock %u; viewport %u; %s",clockCode,viewportCode,audio);
    auto tailLength=strlen(tail);auto room=size-1>tailLength?size-1-tailLength:0;
    auto reasonLength=strlen(reason);if(reasonLength>room)reasonLength=room;
    memcpy(out,reason,reasonLength);out[reasonLength]=0;
    strncat_s(out,size,tail,_TRUNCATE);
}
}
