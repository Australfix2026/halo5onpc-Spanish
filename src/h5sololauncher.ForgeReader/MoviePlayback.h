#pragma once
#include "RuntimeSupport.h"
#include "MovieAudioMix.h"
#include <xaudio2.h>
#include <limits>

namespace h5runtime::movie {
inline uint64_t base=0,bink=0,current=0;
inline uint32_t advances=0,viewport=0,clockResult=0;
// Frame count of the redirected campaign movie (the opening has 7966; the ending movies differ). Every other
// header value checked below is shared by all four campaign movies (1920x1080, 29.97 fps, same audio layout).
inline uint32_t frames=7966;
// H5-028 voices. voiceResult: 0 waiting for the three sound voices; 1 stereo fold-down applied (re-checked each frame);
// 2 left as is (5.1/7.1 output, diagnosis only); 3 left as is (layout differs, see voiceNote); 4 XAudio2 refused the
// fold-down (originals restored); 5 the voices never started; 6 native fault; 7 a later re-check could not read a matrix.
struct VoiceReport{uint32_t masterChannels,channelMask,masterRate,sourceChannels[3],matrixRead[3];float volume[3],channelVolumes[3][2],matrix[3][2*mix::MaxOutputs];};
inline VoiceReport voices{};
inline volatile LONG voiceResult=0,voiceReapplied=0;
inline IXAudio2SourceVoice* appliedVoices[3]{};inline float appliedLevels[3][2*mix::MaxOutputs]{};
inline const char* voiceNote="";
inline uint32_t voiceFrames=0;
// Bink tracks Forge asked for before this movie opened (BinkSetSoundTrack), when that call was observed.
inline uint32_t openedTracks[8]{},openedTrackCount=0;inline volatile LONG openedTracksKnown=0;
inline void reset(uint32_t count=7966){advances=0;viewport=0;clockResult=0;frames=count;
    InterlockedExchange(&voiceResult,0);InterlockedExchange(&voiceReapplied,0);voiceNote="";voiceFrames=0;voices=VoiceReport{};InterlockedExchange(&openedTracksKnown,0);openedTrackCount=0;}
inline void fullscreen(void* handle){
    if(viewport || current!=reinterpret_cast<uint64_t>(handle))return;auto object=reinterpret_cast<unsigned char*>(base+0x5eb2b90);auto header=reinterpret_cast<uint32_t*>(handle);auto rect=reinterpret_cast<float*>(object+48);
    bool initial=rect[0]==0 && rect[1]==1 && rect[2]==0 && rect[3]==1;
    bool centered=rect[0]>0 && rect[1]<1 && rect[2]>0 && rect[3]<1 && rect[0]+rect[1]==1 && rect[2]+rect[3]==1 && rect[1]-rect[0]==rect[3]-rect[2];
    if(*reinterpret_cast<void**>(object+16)!=handle || header[0]!=1920 || header[1]!=1080 || header[2]!=frames || header[5]!=2997 || header[6]!=100 || *reinterpret_cast<uint32_t*>(object+32)!=0x380012 || !(initial || centered)){viewport=2;return;}
    *reinterpret_cast<uint32_t*>(object+32)&=~0x80000u;const float full[]={0,1,0,1};memcpy(object+48,full,sizeof(full));MemoryBarrier();viewport=1;
}
inline void alignClock(void* handle){
    if(current!=reinterpret_cast<uint64_t>(handle) || (clockResult && clockResult!=10))return;auto bytes=reinterpret_cast<unsigned char*>(handle);auto header=reinterpret_cast<uint32_t*>(handle);
    if(header[0]!=1920 || header[1]!=1080 || header[2]!=frames || header[5]!=2997 || header[6]!=100 || *reinterpret_cast<uint32_t*>(bytes+0x150)!=3 || *reinterpret_cast<uint32_t*>(bytes+0x534)!=0){clockResult=2;return;}
    auto sounds=*reinterpret_cast<unsigned char**>(bytes+0x1a0);if(!sounds){clockResult=3;return;}uint64_t least=UINT64_MAX,most=0;bool ready=true;
    for(unsigned i=0;i<3;++i){auto sound=sounds+i*0x1c0;auto context=reinterpret_cast<unsigned char*>((reinterpret_cast<uintptr_t>(sound)+0x73)&~uintptr_t(7));
        if(*reinterpret_cast<uint32_t*>(sound+0x34)!=48000 || *reinterpret_cast<uint32_t*>(sound+0x38)!=16 || *reinterpret_cast<uint32_t*>(sound+0x3c)!=2 || !*reinterpret_cast<void**>(context+0x38)){clockResult=4;return;}
        XAUDIO2_VOICE_STATE state{};(*reinterpret_cast<IXAudio2SourceVoice**>(context+0x38))->GetState(&state,0);
        ready=ready && *reinterpret_cast<uint32_t*>(context+0x10)==1 && state.BuffersQueued && state.SamplesPlayed;if(state.SamplesPlayed<least)least=state.SamplesPlayed;if(state.SamplesPlayed>most)most=state.SamplesPlayed;
    }
    // Native preparation starts the video clock before renderer/audio startup.
    // Its zero epoch is explicitly supported by BinkWait's guarded native code.
    if(!advances){if(header[3]!=2 || *reinterpret_cast<uint32_t*>(bytes+0x528)!=1){clockResult=5;return;}*reinterpret_cast<uint32_t*>(bytes+0x53c)=0;MemoryBarrier();clockResult=10;return;}
    if(advances>30){clockResult=6;return;}if(!ready)return;
    if(header[3]!=advances+2 || *reinterpret_cast<uint32_t*>(bytes+0x528)!=advances+1 || most-least>480 || most>48000){clockResult=7;return;}
    if(*reinterpret_cast<uint32_t*>(bink+0x43b18)!=1){clockResult=8;return;}
    auto engine=*reinterpret_cast<IXAudio2**>(bink+0x43b10);auto master=*reinterpret_cast<IXAudio2MasteringVoice**>(bink+0x43b08);if(!engine || !master){clockResult=8;return;}
    XAUDIO2_VOICE_DETAILS details{};XAUDIO2_PERFORMANCE_DATA performance{};master->GetVoiceDetails(&details);engine->GetPerformanceData(&performance);
    // 48 or 44.1 kHz output (H5-028); any other rate, too much latency or an audio glitch still fails as before.
    if(!audioclock::latencyAcceptable(performance.CurrentLatencyInSamples,details.InputSampleRate) || performance.GlitchesSinceEngineStarted){clockResult=9;return;}
    LARGE_INTEGER qpc,frequency;QueryPerformanceCounter(&qpc);QueryPerformanceFrequency(&frequency);if(frequency.QuadPart<=0){clockResult=9;return;}
    auto now=(uint64_t(qpc.QuadPart)*1000+uint64_t(frequency.QuadPart)/2-1)/uint64_t(frequency.QuadPart);
    auto epoch=audioclock::epoch(now,least,performance.CurrentLatencyInSamples,details.InputSampleRate);
    *reinterpret_cast<uint32_t*>(bytes+0x540)=0;*reinterpret_cast<uint32_t*>(bytes+0x53c)=epoch;MemoryBarrier();clockResult=1;
}
inline void stopVoices(LONG result,const char* note){voiceNote=note;MemoryBarrier();InterlockedExchange(&voiceResult,result);}
// H5-028. Runs after each frame of a redirected campaign movie (not the credits). Uses the same sound accessors as
// alignClock. Once the three source voices play, records the output layout and each voice's matrix, then on a
// two-channel output folds the dialogue (centre) and surround tracks into left/right. Every check happens before the
// first write; on any mismatch nothing is written and the reason goes to the status message. The audio clock and the
// screen layout are not touched.
inline void mixVoices(void* handle){
    if(current!=reinterpret_cast<uint64_t>(handle))return;auto state=voiceResult;if(state!=0 && state!=1)return;
    auto bytes=reinterpret_cast<unsigned char*>(handle);
    if(*reinterpret_cast<uint32_t*>(bytes+0x150)!=3){stopVoices(3,"the movie did not open 3 sound tracks");return;}
    auto sounds=*reinterpret_cast<unsigned char**>(bytes+0x1a0);IXAudio2SourceVoice* list[3]{};bool ready=sounds!=nullptr;
    if(sounds)for(unsigned i=0;i<3;++i){auto sound=sounds+i*0x1c0;auto context=reinterpret_cast<unsigned char*>((reinterpret_cast<uintptr_t>(sound)+0x73)&~uintptr_t(7));
        if(*reinterpret_cast<uint32_t*>(sound+0x34)!=48000 || *reinterpret_cast<uint32_t*>(sound+0x38)!=16 || *reinterpret_cast<uint32_t*>(sound+0x3c)!=2){stopVoices(3,"a sound track is not 48 kHz 16-bit stereo");return;}
        list[i]=*reinterpret_cast<IXAudio2SourceVoice**>(context+0x38);if(!list[i]){ready=false;continue;}
        XAUDIO2_VOICE_STATE voiceState{};list[i]->GetState(&voiceState,0);ready=ready && voiceState.SamplesPlayed>0;
    }
    const auto unread=std::numeric_limits<float>::quiet_NaN();
    if(state==1){
        // Bink may set its own levels again (volume changes); put the fold-down back and count it.
        for(unsigned i=0;i<3;++i){if(!list[i])return;if(list[i]!=appliedVoices[i]){stopVoices(3,"the sound voices changed during the movie");return;}}
        for(unsigned i=0;i<3;++i){float now[4];for(auto& level:now)level=unread;list[i]->GetOutputMatrix(nullptr,2,2,now);
            if(!mix::readable(now,4)){stopVoices(7,"a voice matrix could not be read again");return;}
            if(mix::sameLevels(now,appliedLevels[i],4))continue;
            if(FAILED(list[i]->SetOutputMatrix(nullptr,2,2,appliedLevels[i],XAUDIO2_COMMIT_NOW))){stopVoices(4,"XAudio2 refused the fold-down again");return;}
            InterlockedIncrement(&voiceReapplied);
        }
        return;
    }
    if(!ready){if(++voiceFrames>900)stopVoices(5,"the movie's sound voices did not start");return;}
    if(*reinterpret_cast<uint32_t*>(bink+0x43b18)!=1){stopVoices(3,"Bink's audio output is not active");return;}
    auto master=*reinterpret_cast<IXAudio2MasteringVoice**>(bink+0x43b08);if(!master){stopVoices(3,"Bink has no mastering voice");return;}
    XAUDIO2_VOICE_DETAILS output{};master->GetVoiceDetails(&output);DWORD mask=0;
    voices.masterChannels=output.InputChannels;voices.masterRate=output.InputSampleRate;voices.channelMask=SUCCEEDED(master->GetChannelMask(&mask))?mask:0xffffffffu;
    if(output.InputChannels==0 || output.InputChannels>mix::MaxOutputs){stopVoices(3,"the output channel count is unexpected");return;}
    float wanted[3][2*mix::MaxOutputs];bool readAll=true,unsupported=false,leave=false;
    for(unsigned i=0;i<3;++i){XAUDIO2_VOICE_DETAILS source{};list[i]->GetVoiceDetails(&source);voices.sourceChannels[i]=source.InputChannels;
        // Read-only: Bink could also lower a track with its voice or per-channel volume rather than the matrix.
        list[i]->GetVolume(&voices.volume[i]);if(source.InputChannels==2)list[i]->GetChannelVolumes(2,voices.channelVolumes[i]);
        auto matrix=voices.matrix[i];for(unsigned j=0;j<2*mix::MaxOutputs;++j)matrix[j]=unread;
        if(source.InputChannels==2)list[i]->GetOutputMatrix(nullptr,2,output.InputChannels,matrix);
        voices.matrixRead[i]=mix::readable(matrix,2*output.InputChannels)?1:0;readAll=readAll && voices.matrixRead[i];
        auto plan=mix::stereoFold(i,source.InputChannels,output.InputChannels,voices.channelMask,wanted[i]);unsupported=unsupported || plan==mix::Plan::Unsupported;leave=leave || plan==mix::Plan::Leave;
    }
    MemoryBarrier();
    if(unsupported){stopVoices(3,"the output or voice layout is not the known one");return;}
    if(leave){stopVoices(2,"surround output; left as is");return;}
    if(!readAll){stopVoices(3,"a voice matrix could not be read");return;}
    if(!mix::trackTriplet(openedTracksKnown!=0,openedTrackCount,openedTracks)){stopVoices(3,"the opened tracks are not one language's front/surround/centre set");return;}
    for(unsigned i=0;i<3;++i){
        if(FAILED(list[i]->SetOutputMatrix(nullptr,2,2,wanted[i],XAUDIO2_COMMIT_NOW))){
            for(unsigned j=0;j<i;++j)list[j]->SetOutputMatrix(nullptr,2,2,voices.matrix[j],XAUDIO2_COMMIT_NOW);
            stopVoices(4,"XAudio2 refused the fold-down; original levels restored");return;
        }
        appliedVoices[i]=list[i];memcpy(appliedLevels[i],wanted[i],sizeof(wanted[i]));
    }
    stopVoices(1,"stereo fold-down applied");
}
inline void beforeFrame(void* handle){__try{fullscreen(handle);}__except(EXCEPTION_EXECUTE_HANDLER){viewport=3;}}
inline void afterFrame(void* handle){__try{alignClock(handle);}__except(EXCEPTION_EXECUTE_HANDLER){clockResult=11;}
    __try{mixVoices(handle);}__except(EXCEPTION_EXECUTE_HANDLER){stopVoices(6,"a native fault stopped the voice check");}
    if(current==reinterpret_cast<uint64_t>(handle))++advances;}
}
