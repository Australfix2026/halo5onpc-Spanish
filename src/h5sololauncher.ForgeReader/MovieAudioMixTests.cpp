#ifdef NDEBUG
#undef NDEBUG
#endif
#include "MovieAudioMix.h"
#include "MovieStatus.h"
#include <cassert>
#include <cstring>
#include <cstdio>
#include <limits>
using namespace h5runtime::movie::mix;

static void expectLevels(const float (&levels)[2*MaxOutputs],const float (&expected)[4]){
    assert(sameLevels(levels,expected,4));
    for(unsigned i=4;i<2*MaxOutputs;++i)assert(levels[i]==0);
}
int main(){
    float levels[2*MaxOutputs];
    // Two-channel output (mask stereo or none): front 1:1, surround and centre at -3 dB, LFE dropped.
    // XAudio2 order: [L->L, R->L, L->R, R->R].
    assert(stereoFold(0,2,2,0x3,levels)==Plan::Apply);expectLevels(levels,{1,0,0,1});
    assert(stereoFold(1,2,2,0x3,levels)==Plan::Apply);expectLevels(levels,{Half,0,0,Half});
    assert(stereoFold(2,2,2,0x3,levels)==Plan::Apply);expectLevels(levels,{Half,0,Half,0});
    assert(stereoFold(2,2,2,0,levels)==Plan::Apply);expectLevels(levels,{Half,0,Half,0});
    assert(levels[1]==0 && levels[3]==0); // the LFE (source R) reaches neither speaker
    // 5.1 and 7.1 outputs: nothing changes, diagnosis only.
    assert(stereoFold(0,2,6,0x3f,levels)==Plan::Leave);
    assert(stereoFold(2,2,6,0x3f,levels)==Plan::Leave);
    assert(stereoFold(2,2,8,0x63f,levels)==Plan::Leave);
    for(auto level:levels)assert(level==0);
    // Unexpected formats: never written.
    assert(stereoFold(3,2,2,0x3,levels)==Plan::Unsupported);   // a fourth track
    assert(stereoFold(0,1,2,0x3,levels)==Plan::Unsupported);   // mono source
    assert(stereoFold(0,6,2,0x3,levels)==Plan::Unsupported);   // multichannel source
    assert(stereoFold(0,2,0,0x3,levels)==Plan::Unsupported);   // no output channels
    assert(stereoFold(0,2,1,0x4,levels)==Plan::Unsupported);   // mono output
    assert(stereoFold(0,2,4,0x33,levels)==Plan::Unsupported);  // quad output
    assert(stereoFold(0,2,9,0,levels)==Plan::Unsupported);     // more than 8 channels
    assert(stereoFold(0,2,2,0x4,levels)==Plan::Unsupported);   // two channels that are not left/right
    assert(stereoFold(0,2,2,0xffffffffu,levels)==Plan::Unsupported); // mask unavailable
    for(auto level:levels)assert(level==0);
    // Matrix comparison and read-back checks.
    const float a[4]{1,0,0,1},b[4]{1,0,0,1.00001f},c[4]{1,0,0,0.5f};
    assert(sameLevels(a,b,4) && !sameLevels(a,c,4));
    const float nan=std::numeric_limits<float>::quiet_NaN();const float unread[4]{nan,nan,nan,nan},negative[4]{1,0,-1,1};
    assert(readable(a,4) && !readable(unread,4) && !readable(negative,4) && !sameLevels(a,unread,4));
    // Track sets: one language's consecutive front/surround/centre tracks, or not observed.
    const uint32_t english[3]{0,1,2},second[3]{9,10,11},third[3]{36,37,38},mixed[3]{0,10,11},shifted[3]{1,2,3};
    assert(trackTriplet(true,3,english) && trackTriplet(true,3,second) && trackTriplet(true,3,third));
    assert(!trackTriplet(true,3,mixed) && !trackTriplet(true,3,shifted) && !trackTriplet(true,1,english) && !trackTriplet(true,4,english));
    assert(trackTriplet(false,0,nullptr));
    // Audio clock (H5-028): 48 and 44.1 kHz outputs are accepted, any other rate is not.
    namespace audioclock=h5runtime::movie::audioclock;
    assert(audioclock::outputRate(48000) && audioclock::outputRate(44100));
    assert(!audioclock::outputRate(96000) && !audioclock::outputRate(32000) && !audioclock::outputRate(0) && !audioclock::outputRate(44101));
    assert(audioclock::latencyAcceptable(24000,48000) && !audioclock::latencyAcceptable(24001,48000)); // unchanged limit at 48 kHz
    assert(audioclock::latencyAcceptable(22050,44100) && !audioclock::latencyAcceptable(22051,44100)); // half a second at 44.1 kHz
    assert(!audioclock::latencyAcceptable(0,96000) && !audioclock::latencyAcceptable(0,22050));
    // 48 kHz: identical to the former formula now-(least*1000+24000)/48000+(latency*1000+24000)/48000.
    const uint64_t leasts[]{0,1,480,47999,48000};const uint32_t latencies[]{0,960,4800,24000};
    for(uint64_t least:leasts)for(uint32_t latency:latencies){
        const uint64_t now=123456789;auto former=uint32_t(now-(least*1000+24000)/48000+(uint64_t(latency)*1000+48000/2)/48000);
        assert(audioclock::epoch(now,least,latency,48000)==former);
    }
    // 44.1 kHz: the played source audio still counts at 48 kHz; only the output latency uses 44.1 kHz.
    assert(audioclock::epoch(100000,48000,4410,44100)==100000-1000+100);  // 1 s played, 100 ms latency
    assert(audioclock::epoch(100000,24000,441,44100)==100000-500+10);     // 0.5 s played, 10 ms latency
    assert(audioclock::epoch(100000,48000,4800,48000)==100000-1000+100);  // same timing at 48 kHz
    // Phase-3 status message: the failure, then the clock/viewport codes and the voice diagnosis.
    char message[512];
    h5runtime::movie::status::failure(message,sizeof(message),"The opening movie's audio clock could not be aligned. Copy details for the movie status.",7,1,"audio m0 fix 1 (stereo fold-down applied) reapplied 0");
    assert(strcmp(message,"The opening movie's audio clock could not be aligned. Copy details for the movie status.; clock 7; viewport 1; audio m0 fix 1 (stereo fold-down applied) reapplied 0")==0);
    h5runtime::movie::status::failure(message,sizeof(message),"Campaign movie preparation failed.",0,0,nullptr);
    assert(strcmp(message,"Campaign movie preparation failed.; clock 0; viewport 0; ")==0);
    // A long failure is cut, never the codes or the diagnosis.
    char reason[700];memset(reason,'x',sizeof(reason)-1);reason[sizeof(reason)-1]=0;
    char audio[360];memset(audio,'a',sizeof(audio)-1);audio[sizeof(audio)-1]=0;
    h5runtime::movie::status::failure(message,sizeof(message),reason,11,3,audio);
    auto length=strlen(message);assert(length==sizeof(message)-1);
    const char* tail=strstr(message,"; clock 11; viewport 3; ");assert(tail && strlen(tail)==strlen("; clock 11; viewport 3; ")+strlen(audio));
    assert(message[0]=='x');
    // A tiny buffer stays terminated.
    char small[8];h5runtime::movie::status::failure(small,sizeof(small),"abc",1,1,"zzz");assert(strlen(small)<sizeof(small));
    std::puts("MovieAudioMix tests passed");
    return 0;
}
