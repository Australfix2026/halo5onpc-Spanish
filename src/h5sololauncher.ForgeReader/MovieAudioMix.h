#pragma once
#include <cmath>
#include <cstdint>

// H5-028: the campaign movies carry 5.1 sound as three stereo Bink tracks per language:
//   track 0 = front left/right, track 1 = surround left/right, track 2 = left: CENTRE (dialogue), right: LFE.
// On a two-channel output the dialogue track must be folded into both speakers, or the voices are almost lost.
// Pure functions only (no XAudio2 calls), so the native tests can check them.
namespace h5runtime::movie::mix {
enum class Plan : uint32_t { Apply=1, Leave=2, Unsupported=3 };
constexpr uint32_t MaxOutputs=8;
constexpr float Half=0.707f; // -3 dB, the usual ITU fold-down level for centre and surround.
// XAudio2 level matrix order: levels[source + sourceChannels*destination].
// Apply: levels holds the stereo fold-down for that track. Leave: output is 5.1 or 7.1, nothing to change.
// Unsupported: something does not match the known layout; nothing must be written.
inline Plan stereoFold(uint32_t track,uint32_t sourceChannels,uint32_t outputChannels,uint32_t channelMask,float (&levels)[2*MaxOutputs]) {
    for(auto& level:levels)level=0;
    if(track>2 || sourceChannels!=2 || outputChannels==0 || outputChannels>MaxOutputs)return Plan::Unsupported;
    if(outputChannels==6 || outputChannels==8)return Plan::Leave;
    // 0x3 = SPEAKER_FRONT_LEFT|SPEAKER_FRONT_RIGHT; 0 = the device gave no mask (plain stereo).
    if(outputChannels!=2 || (channelMask!=0x3 && channelMask!=0))return Plan::Unsupported;
    if(track==0){levels[0]=1;levels[3]=1;}                 // front: L->L, R->R
    else if(track==1){levels[0]=Half;levels[3]=Half;}      // surround: L->L, R->R at -3 dB
    else{levels[0]=Half;levels[2]=Half;}                   // centre (source L) -> both speakers at -3 dB; LFE (source R) dropped
    return Plan::Apply;
}
// True when every level matches (XAudio2 keeps the floats it was given; the tolerance only absorbs rounding).
inline bool sameLevels(const float* a,const float* b,uint32_t count) {
    for(uint32_t i=0;i<count;++i)if(!(std::fabs(a[i]-b[i])<=1e-4f))return false;
    return true;
}
// True when a matrix read back from XAudio2 is usable (the caller pre-fills it with NaN to detect a rejected read).
inline bool readable(const float* levels,uint32_t count) {
    for(uint32_t i=0;i<count;++i)if(!std::isfinite(levels[i]) || levels[i]<0 || levels[i]>16)return false;
    return true;
}
}
// H5-028: the opening's audio clock. The movie's source voices always play 48 kHz samples; the mastering voice runs at
// the Windows output device's rate. Until 07/12/2026 only 48 kHz output was accepted, so a 44.1 kHz device failed the
// alignment (status "clock 9") and stopped the launcher's monitoring.
namespace h5runtime::movie::audioclock {
constexpr uint32_t SourceRate=48000;
inline bool outputRate(uint32_t rate){return rate==48000 || rate==44100;}
// Output latency above half a second is not trusted (24000 samples at 48 kHz, as before).
inline bool latencyAcceptable(uint32_t latencySamples,uint32_t rate){return outputRate(rate) && latencySamples<=rate/2;}
// Movie clock epoch in milliseconds: now minus the audio already played (source samples, 48 kHz) plus the output
// latency (mastering-voice samples, converted with the mastering voice's own rate). Same rounding as before.
inline uint32_t epoch(uint64_t nowMs,uint64_t leastSourceSamples,uint32_t latencySamples,uint32_t rate){
    return uint32_t(nowMs-(leastSourceSamples*1000+SourceRate/2)/SourceRate+(uint64_t(latencySamples)*1000+rate/2)/rate);
}
}
namespace h5runtime::movie::mix {
// The three tracks Forge opened must be one language's consecutive front/surround/centre triplet.
// The movies hold 0,1,2 / 9,10,11 / 36,37,38; known=false means the track list was not observed.
inline bool trackTriplet(bool known,uint32_t count,const uint32_t* tracks) {
    if(!known)return true;
    if(count!=3)return false;
    return (tracks[0]==0 || tracks[0]==9 || tracks[0]==36) && tracks[1]==tracks[0]+1 && tracks[2]==tracks[0]+2;
}
}
