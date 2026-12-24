#include "MoviePlayback.h"
#include "MovieGuards.h"
#include "MovieStatus.h"
#include "ContentFiles.h"

namespace h5runtime::movie {
struct Request{uint32_t magic,version,operation,status;uint64_t creation;uint32_t phase,redirects,viewport,clock;char message[512];wchar_t configuration[2048];char sha256[65];unsigned char padding[7];};
static_assert(sizeof(Request)==4720);
using BinkOpen=void*(WINAPI*)(const char*,uint32_t);
using BinkUnary=void(WINAPI*)(void*);
inline BinkOpen nativeOpen=nullptr;inline BinkUnary nativeNext=nullptr,nativeClose=nullptr;
inline decltype(&CreateFile2) nativeFile=nullptr;
// Halo 5 plays four campaign movies that Forge does not ship: the opening (cin_010) and, in Guardians, the
// trials, ending and Legendary ending movies (H5-026). Entry 0 is always the opening. Each movie is served
// from the verified cache copy through a private alias name that only this helper's file hook resolves.
// The campaign credits replace Forge's own file of the same name, so they are served first, not only when Forge's
// open fails. They keep Forge's own playback (no layout or clock adjustment): their format matches Forge's movies.
static const char* const supported[]={"cin_010_halsey_60.bk2","cin_180_trials_60.bk2","cin_190_endgame_60.bk2","cin_195_legendary_60.bk2","halo_5_credits_60.bk2"};
static bool isCredits(const std::string& leaf){return leaf=="halo_5_credits_60.bk2";}
// ready: 1 once the cache copy passed its full check. The opening is checked before the helper reports ready;
// the ending movies are checked afterwards in the background so Play does not wait for them.
struct Movie{std::string leaf;content::File file;uint32_t frames=0;bool credits=false;volatile LONG ready=0;wchar_t alias[32]{};char aliasA[32]{};};
static volatile LONG endingFailures=0;
static std::vector<Movie> movies;
static uint64_t creation=0;
static std::string digest,forgePath;
static std::wstring forgeDirectory;
static volatile LONG phase=0,redirects=0,currentIndex=-1,endingRedirects=0;
static char failure[512]{};
static SRWLOCK failureLock=SRWLOCK_INIT;
static void fail(const char* message){AcquireSRWLockExclusive(&failureLock);if(!failure[0])strncpy_s(failure,message,_TRUNCATE);ReleaseSRWLockExclusive(&failureLock);InterlockedExchange(&phase,3);}
static SRWLOCK operationLock=SRWLOCK_INIT;
static int aliasIndex(LPCWSTR name){
    if(!name)return -1;auto leaf=wcsrchr(name,L'\\');leaf=leaf?leaf+1:name;
    for(size_t i=0;i<movies.size();++i)if(_wcsicmp(leaf,movies[i].alias)==0){wchar_t full[32768];auto count=GetFullPathNameW(name,32768,full,nullptr);auto prefix=forgeDirectory+L"\\";if(count>0 && count<32768 && _wcsnicmp(full,prefix.c_str(),prefix.size())==0)return static_cast<int>(i);}
    return -1;
}
static HANDLE WINAPI openFile(LPCWSTR name,DWORD access,DWORD share,DWORD disposition,LPCREATEFILE2_EXTENDED_PARAMETERS parameters){
    auto incoming=GetLastError();auto index=aliasIndex(name);bool replace=index>=0;
    if(replace && (disposition!=OPEN_EXISTING || (access&(GENERIC_WRITE|DELETE|FILE_WRITE_DATA|FILE_APPEND_DATA)))){SetLastError(ERROR_ACCESS_DENIED);return INVALID_HANDLE_VALUE;}
    SetLastError(incoming);auto handle=nativeFile(replace?movies[index].file.target.c_str():name,access,share,disposition,parameters);auto error=GetLastError();
    if(replace && handle!=INVALID_HANDLE_VALUE){auto& file=movies[index].file;BY_HANDLE_FILE_INFORMATION info{};if(!GetFileInformationByHandle(handle,&info) || info.dwVolumeSerialNumber!=file.identity.dwVolumeSerialNumber || info.nFileIndexHigh!=file.identity.nFileIndexHigh || info.nFileIndexLow!=file.identity.nFileIndexLow){CloseHandle(handle);handle=INVALID_HANDLE_VALUE;error=ERROR_FILE_INVALID;}}
    SetLastError(error);return handle;
}
// Diagnostics: what Forge asked the movie decoder for. Reported in the status message.
static volatile LONG opens=0;static char lastOpen[400]{};static uint32_t lastFlags=0;static SRWLOCK openLock=SRWLOCK_INIT;
static void noteOpen(const char* path,uint32_t flags){InterlockedIncrement(&opens);AcquireSRWLockExclusive(&openLock);strncpy_s(lastOpen,path?path:"(null)",_TRUNCATE);lastFlags=flags;ReleaseSRWLockExclusive(&openLock);}
// H5-028 diagnostics: the Bink sound tracks Forge selects before opening a movie. BinkSetSoundTrack keeps the list
// for the next BinkOpen, so the latest list is copied when a campaign movie is redirected. The import slot is found
// by walking Forge's own import table for the decoder's export (no fixed offset); without it the tracks show as unknown.
using BinkTracks=void(WINAPI*)(uint32_t,uint32_t*);
inline BinkTracks nativeTracks=nullptr;
static volatile LONG trackCalls=0;static uint32_t lastTracks[8]{},lastTrackCount=0;static SRWLOCK trackLock=SRWLOCK_INIT;
static const char* tracksHook="not installed";
static void copyTracks(uint32_t count,const uint32_t* tracks){__try{for(uint32_t i=0;i<count && i<8;++i)lastTracks[i]=tracks[i];}__except(EXCEPTION_EXECUTE_HANDLER){count=0;}lastTrackCount=count;}
static void WINAPI setTracks(uint32_t count,uint32_t* tracks){auto incoming=GetLastError();InterlockedIncrement(&trackCalls);AcquireSRWLockExclusive(&trackLock);copyTracks(tracks?count:0,tracks);ReleaseSRWLockExclusive(&trackLock);SetLastError(incoming);nativeTracks(count,tracks);}
static void noteOpenedTracks(){AcquireSRWLockShared(&trackLock);auto known=trackCalls>0;openedTrackCount=lastTrackCount;memcpy(openedTracks,lastTracks,sizeof(openedTracks));ReleaseSRWLockShared(&trackLock);MemoryBarrier();InterlockedExchange(&openedTracksKnown,known?1:0);}
// Returns the one import slot of Forge's image that holds target from the named module, or 0 (none, several, or unreadable).
static uint64_t findImportSlot(uint64_t image,const char* module,void* target){
    uint64_t found=0;unsigned matches=0;
    __try{
        auto dos=reinterpret_cast<IMAGE_DOS_HEADER*>(image);if(dos->e_magic!=IMAGE_DOS_SIGNATURE)return 0;
        auto nt=reinterpret_cast<IMAGE_NT_HEADERS64*>(image+dos->e_lfanew);if(nt->Signature!=IMAGE_NT_SIGNATURE || nt->OptionalHeader.Magic!=IMAGE_NT_OPTIONAL_HDR64_MAGIC)return 0;
        auto size=nt->OptionalHeader.SizeOfImage;auto& directory=nt->OptionalHeader.DataDirectory[IMAGE_DIRECTORY_ENTRY_IMPORT];
        if(!directory.VirtualAddress || directory.VirtualAddress>=size || directory.Size>size-directory.VirtualAddress)return 0;
        for(auto descriptor=reinterpret_cast<IMAGE_IMPORT_DESCRIPTOR*>(image+directory.VirtualAddress);descriptor->Name;++descriptor){
            if(descriptor->Name>=size || descriptor->FirstThunk>=size || _stricmp(reinterpret_cast<const char*>(image+descriptor->Name),module)!=0)continue;
            for(auto slot=reinterpret_cast<uint64_t*>(image+descriptor->FirstThunk);*slot && reinterpret_cast<uint64_t>(slot)<image+size;++slot)
                if(*slot==reinterpret_cast<uint64_t>(target)){found=reinterpret_cast<uint64_t>(slot);++matches;}
        }
    }__except(EXCEPTION_EXECUTE_HANDLER){return 0;}
    return matches==1?found:0;
}
static bool endsWith(const char* path,const char* ending){auto a=strlen(path),b=strlen(ending);return a>=b && _stricmp(path+a-b,ending)==0 && (a==b || path[a-b-1]=='\\' || path[a-b-1]=='/');}
// Forge may name the movie relative to its folder or with a full path. When Forge is installed on another
// drive, that full path can use the registered C:\Program Files\WindowsApps root while GetModuleFileNameW
// reports the physical X:\WindowsApps root, so match the bink\<movie> tail rather than one exact root.
static int requested(const char* path,uint32_t flags){
    if(!path || (flags&0x0c000000))return -1;
    for(size_t i=0;i<movies.size();++i){auto& leaf=movies[i].leaf;
        if(endsWith(path,("bink\\"+leaf).c_str()) || endsWith(path,("bink/"+leaf).c_str()) || _stricmp(path,(forgePath+"\\bink\\"+leaf).c_str())==0)return static_cast<int>(i);}
    return -1;
}
static void* WINAPI open(const char* path,uint32_t flags){noteOpen(path,flags);auto index=phase==2?requested(path,flags):-1;if(index>=0 && !InterlockedCompareExchange(&movies[index].ready,0,0))index=-1;
    if(index>=0 && movies[index].credits){auto incoming=GetLastError();auto handle=nativeOpen(movies[index].aliasA,flags);
        if(handle){InterlockedIncrement(&redirects);InterlockedIncrement(&endingRedirects);return handle;}SetLastError(incoming);}
    auto handle=nativeOpen(path,flags);auto error=GetLastError();
    if(!handle && index>=0 && !movies[index].credits){auto& movie=movies[index];SetLastError(error);handle=nativeOpen(movie.aliasA,flags);error=GetLastError();
        if(handle){reset(movie.frames);noteOpenedTracks();InterlockedExchange(&currentIndex,index);InterlockedExchange64(reinterpret_cast<volatile LONG64*>(&current),reinterpret_cast<LONG64>(handle));InterlockedIncrement(&redirects);if(index>0)InterlockedIncrement(&endingRedirects);}
        else if(index==0)fail("Forge's movie decoder could not open the verified campaign opening movie.");
        // An ending movie that cannot open leaves Forge's own behaviour (no movie); the status message shows it.
    }
    SetLastError(error);return handle;
}
static void WINAPI next(void* handle){auto incoming=GetLastError();beforeFrame(handle);SetLastError(incoming);nativeNext(handle);auto error=GetLastError();afterFrame(handle);
    // The opening keeps its strict layout checks. For the ending movies a layout or clock difference only skips
    // that adjustment (both are guarded and write nothing on a mismatch) and is reported in the status message.
    if(current==reinterpret_cast<uint64_t>(handle) && currentIndex==0){
        if(viewport>1)fail("The opening movie's native display layout changed. Copy details for the movie status.");
        else if(clockResult>1 && clockResult!=10)fail("The opening movie's audio clock could not be aligned. Copy details for the movie status.");
    }
    SetLastError(error);}
static void WINAPI close(void* handle){if(current==reinterpret_cast<uint64_t>(handle))InterlockedExchange64(reinterpret_cast<volatile LONG64*>(&current),0);nativeClose(handle);}
static bool exchange(uint64_t address,void* from,void* to){auto slot=reinterpret_cast<void**>(address);DWORD old=0,unused=0;if(!VirtualProtect(slot,8,PAGE_READWRITE,&old))return false;auto changed=InterlockedCompareExchangePointer(slot,to,from)==from;return VirtualProtect(slot,8,old,&unused) && changed;}
static void checkMovie(Movie& movie,bool opening){
    content::verify(movie.file);if(opening)require(movie.file.length==355451652,"The campaign opening movie has an unsupported length.");
    LARGE_INTEGER start{};uint32_t header[11]{};DWORD read=0;
    require(SetFilePointerEx(movie.file.locked,start,nullptr,FILE_BEGIN) && ReadFile(movie.file.locked,header,sizeof(header),&read,nullptr) && read==sizeof(header),"A campaign movie could not be read.");
    bool format=movie.credits?header[7]==30000 && header[8]==1001 && header[9]==0x10 && header[10]==3:header[7]==2997 && header[8]==100 && header[9]==0x12 && header[10]==9;
    require((header[0]==0x6932424b || (movie.credits && header[0]==0x6732424b)) && (!opening || header[2]==7966) && header[2]>0 && header[5]==1920 && header[6]==1080 && format,
        opening?"The campaign opening movie has an unsupported header.":"A campaign ending movie has an unsupported header.");
    movie.frames=header[2];
}
static void activate(){
    movieGuards(base,bink);checkMovie(movies[0],true);InterlockedExchange(&movies[0].ready,1);
    nativeOpen=reinterpret_cast<BinkOpen>(GetProcAddress(reinterpret_cast<HMODULE>(bink),"BinkOpen"));nativeNext=reinterpret_cast<BinkUnary>(GetProcAddress(reinterpret_cast<HMODULE>(bink),"BinkNextFrame"));nativeClose=reinterpret_cast<BinkUnary>(GetProcAddress(reinterpret_cast<HMODULE>(bink),"BinkClose"));
    nativeFile=reinterpret_cast<decltype(nativeFile)>(GetProcAddress(GetModuleHandleW(L"kernelbase.dll"),"CreateFile2"));
    require(nativeOpen && nativeNext && nativeClose && nativeFile && value<void*>(base+0x32856e0)==reinterpret_cast<void*>(nativeOpen) && value<void*>(base+0x3285640)==reinterpret_cast<void*>(nativeNext) && value<void*>(base+0x3285630)==reinterpret_cast<void*>(nativeClose) && value<void*>(bink+0x31068)==reinterpret_cast<void*>(nativeFile),"A movie playback function is already modified or has changed.");
    require(exchange(bink+0x31068,reinterpret_cast<void*>(nativeFile),reinterpret_cast<void*>(openFile)),"Could not prepare Unicode campaign movie access. Restart Forge.");
    require(exchange(base+0x32856e0,reinterpret_cast<void*>(nativeOpen),reinterpret_cast<void*>(open)) && exchange(base+0x3285640,reinterpret_cast<void*>(nativeNext),reinterpret_cast<void*>(next)) && exchange(base+0x3285630,reinterpret_cast<void*>(nativeClose),reinterpret_cast<void*>(close)),"Could not install campaign movie playback. Restart Forge.");
    // Optional (diagnostics only): record the sound tracks Forge selects. A missing or ambiguous import leaves it out.
    nativeTracks=reinterpret_cast<BinkTracks>(GetProcAddress(reinterpret_cast<HMODULE>(bink),"BinkSetSoundTrack"));
    if(!nativeTracks)tracksHook="no export";
    else if(auto slot=findImportSlot(base,"bink2winrt_x64.uni10.dll",reinterpret_cast<void*>(nativeTracks));!slot)tracksHook="no single import";
    else tracksHook=exchange(slot,reinterpret_cast<void*>(nativeTracks),reinterpret_cast<void*>(setTracks))?"ok":"exchange failed";
    InterlockedExchange(&phase,2);
    // An ending movie that fails its check is left to Forge (no movie, as before) and counted in the status message.
    for(size_t i=1;i<movies.size();++i){try{checkMovie(movies[i],false);InterlockedExchange(&movies[i].ready,1);}catch(...){InterlockedIncrement(&endingFailures);}}
}
static void activateCaught(){try{activate();}catch(const std::exception& error){fail(error.what());}catch(...){fail("Campaign movie preparation failed.");}}
static DWORD WINAPI background(void*){__try{activateCaught();}__except(EXCEPTION_EXECUTE_HANDLER){fail("A native fault interrupted campaign movie preparation. Restart Forge.");}return 0;}
// Version 1: the opening only. Version 2: a count (1-5) of {movie name, cache path, length, digest}; the
// opening comes first and each ending movie appears at most once.
static std::vector<Movie> parse(const std::vector<unsigned char>& data){
    content::Wire wire(data);require(wire.number<uint32_t>()==0x564d3548,"The campaign movie configuration is incompatible.");auto version=wire.number<uint32_t>();
    require((version==1 || version==2) && wire.string()=="Microsoft.Halo5Forge_1.194.6192.2_x64__8wekyb3d8bbwe","The campaign movie configuration is incompatible.");auto root=content::wide(wire.string());
    require(root.size()>3 && root[1]==':' && root[2]=='\\',"The campaign movie must belong to its generated cache.");
    auto count=version==1?1u:wire.number<uint32_t>();require(count>=1 && count<=5,"The campaign movie count is unsupported.");std::vector<Movie> parsed(count);
    for(uint32_t i=0;i<count;++i){auto& movie=parsed[i];movie.leaf=version==1?std::string(supported[0]):wire.string();auto relative=wire.string();
        bool known=false;for(auto name:supported)known=known || movie.leaf==name;
        require(known && (i==0)==(movie.leaf==supported[0]) && relative.rfind("game/movies/",0)==0 && content::suffix(relative,("/"+movie.leaf).c_str()),"The campaign movie must belong to its generated cache.");
        for(uint32_t j=0;j<i;++j)require(parsed[j].leaf!=movie.leaf,"A campaign movie appears twice in its configuration.");
        movie.file.target=root+L"\\"+content::relative(relative);movie.file.length=wire.number<uint64_t>();auto hash=wire.blob(32);require(hash.size()==32 && movie.file.length>0,"The campaign movie configuration has an invalid digest.");memcpy(movie.file.digest.data(),hash.data(),32);
        movie.credits=isCredits(movie.leaf);swprintf_s(movie.alias,L"h5solo-movie-%u.bk2",i);sprintf_s(movie.aliasA,"h5solo-movie-%u.bk2",i);
    }
    require(wire.end(),"The campaign movie configuration has trailing data.");return parsed;
}
// H5-028 status, e.g. "audio m0 fix 1 (stereo fold-down applied) reapplied 0; master 2ch mask 0x3 48000Hz;
// tracks ok 3: 36 37 38 (calls 1); v0 2ch vol 1 ch 1 1 [1 0 0 1]; v1 ...". Volumes and matrices are Bink's before any change,
// in XAudio2 order (source + 2*output channel).
static void voiceStatus(char* out,size_t size){
    auto result=InterlockedCompareExchange(&voiceResult,0,0);auto used=0;auto add=[&](int written){used=written<0?static_cast<int>(size):used+written;}; // -1 = truncated: stop appending
    add(_snprintf_s(out,size,_TRUNCATE,"audio m%ld fix %ld (%s) reapplied %ld",static_cast<long>(currentIndex),static_cast<long>(result),result?voiceNote:"waiting",static_cast<long>(voiceReapplied)));
    if(static_cast<size_t>(used)<size)add(_snprintf_s(out+used,size-used,_TRUNCATE,"; tracks %s",tracksHook));
    if(openedTracksKnown && static_cast<size_t>(used)<size){add(_snprintf_s(out+used,size-used,_TRUNCATE," %u:",openedTrackCount));for(uint32_t i=0;i<openedTrackCount && i<8 && static_cast<size_t>(used)<size;++i)add(_snprintf_s(out+used,size-used,_TRUNCATE," %u",openedTracks[i]));}
    if(static_cast<size_t>(used)<size)add(_snprintf_s(out+used,size-used,_TRUNCATE," (calls %ld)",static_cast<long>(trackCalls)));
    if(!result || result==5 || !voices.masterChannels)return;
    if(static_cast<size_t>(used)<size)add(_snprintf_s(out+used,size-used,_TRUNCATE,"; master %uch mask 0x%x %uHz",voices.masterChannels,voices.channelMask,voices.masterRate));
    auto outputs=voices.masterChannels<=mix::MaxOutputs?voices.masterChannels:0u;
    for(unsigned i=0;i<3 && static_cast<size_t>(used)<size;++i){
        add(_snprintf_s(out+used,size-used,_TRUNCATE,"; v%u %uch vol %.3g ch %.3g %.3g [",i,voices.sourceChannels[i],static_cast<double>(voices.volume[i]),static_cast<double>(voices.channelVolumes[i][0]),static_cast<double>(voices.channelVolumes[i][1])));
        if(!voices.matrixRead[i]){if(static_cast<size_t>(used)<size)add(_snprintf_s(out+used,size-used,_TRUNCATE,"unread]"));continue;}
        for(unsigned j=0;j<2*outputs && static_cast<size_t>(used)<size;++j)add(_snprintf_s(out+used,size-used,_TRUNCATE,j?" %.3g":"%.3g",static_cast<double>(voices.matrix[i][j])));
        if(static_cast<size_t>(used)<size)add(_snprintf_s(out+used,size-used,_TRUNCATE,"]"));
    }
}
static long readyMovies(){long count=0;for(auto& movie:movies)count+=InterlockedCompareExchange(&movie.ready,0,0);return count;}
static void run(Request& request){require(request.magic==0x55563548 && request.version==1 && request.operation<=1,"The campaign movie request is incompatible.");auto currentBase=identity(request.creation);
    require(strnlen_s(request.sha256,65)==64 && wcsnlen_s(request.configuration,2048)<2048,"The campaign movie configuration path or digest is invalid.");if(creation)require(creation==request.creation && digest==request.sha256,"Another campaign movie cache owns this Forge session.");
    if(request.operation==1){require(phase==0,"Campaign movie preparation was already attempted. Restart Forge before retrying.");base=currentBase;bink=reinterpret_cast<uint64_t>(GetModuleHandleW(L"bink2winrt_x64.uni10.dll"));require(bink!=0,"Forge's native movie decoder is not loaded.");
        wchar_t modulePath[32768],imagePath[32768];require(GetModuleFileNameW(nullptr,imagePath,32768)>0 && GetModuleFileNameW(reinterpret_cast<HMODULE>(bink),modulePath,32768)>0,"The native movie decoder path is unavailable.");forgeDirectory=imagePath;forgeDirectory.resize(forgeDirectory.find_last_of(L'\\'));forgePath=utf8(forgeDirectory);require(_wcsicmp(modulePath,(forgeDirectory+L"\\bink2winrt_x64.uni10.dll").c_str())==0,"Forge loaded its movie decoder from an unexpected location.");
        auto input=CreateFileW(request.configuration,GENERIC_READ,FILE_SHARE_READ,nullptr,OPEN_EXISTING,FILE_FLAG_OPEN_REPARSE_POINT,nullptr);require(input!=INVALID_HANDLE_VALUE,"Forge cannot read the campaign movie configuration.");LARGE_INTEGER size{};BY_HANDLE_FILE_INFORMATION info{};bool ok=GetFileSizeEx(input,&size) && size.QuadPart>0 && size.QuadPart<16384 && GetFileInformationByHandle(input,&info) && !(info.dwFileAttributes&(FILE_ATTRIBUTE_DIRECTORY|FILE_ATTRIBUTE_REPARSE_POINT));std::vector<unsigned char> data(ok?static_cast<size_t>(size.QuadPart):0);DWORD read=0;if(ok)ok=ReadFile(input,data.data(),static_cast<DWORD>(data.size()),&read,nullptr) && read==data.size();CloseHandle(input);require(ok && sha(data.data(),data.size())==request.sha256,"The campaign movie configuration changed or is damaged.");
        movies=parse(data);
        creation=request.creation;digest=request.sha256;InterlockedExchange(&phase,1);auto thread=CreateThread(nullptr,0,background,nullptr,0,nullptr);require(thread!=nullptr,"Could not start movie verification.");CloseHandle(thread);
    }
    request.phase=InterlockedCompareExchange(&phase,0,0);request.redirects=redirects;request.viewport=viewport;request.clock=clockResult;if(request.phase==2){
        // The voice diagnosis (H5-028) goes last and is kept whole; the requested path is shortened to its tail to make room.
        char audio[360]{};voiceStatus(audio,sizeof(audio));AcquireSRWLockShared(&openLock);const char* path=opens?lastOpen:"(none)";
        const size_t room=sizeof(request.message)-1-strlen(audio)-2-140;auto length=strlen(path);if(length>room)path+=length-room;
        _snprintf_s(request.message,_TRUNCATE,"movie opens %ld; last %s; flags 0x%08x; movies %zu (ready %ld, failed %ld); ending redirects %ld; %s",static_cast<long>(opens),path,lastFlags,movies.size(),readyMovies(),static_cast<long>(endingFailures),static_cast<long>(endingRedirects),audio);ReleaseSRWLockShared(&openLock);}if(request.phase==3){request.status=ERROR_INVALID_STATE;char audio[360]{};voiceStatus(audio,sizeof(audio));
        AcquireSRWLockShared(&failureLock);status::failure(request.message,sizeof(request.message),failure,clockResult,viewport,audio);ReleaseSRWLockShared(&failureLock);}
}
}
extern "C" __declspec(dllexport) DWORD WINAPI H5Movie(h5runtime::movie::Request* request){using namespace h5runtime::movie;if(!request)return ERROR_INVALID_PARAMETER;AcquireSRWLockExclusive(&operationLock);request->status=0;request->message[0]=0;
    try{run(*request);}catch(const std::exception& error){request->status=ERROR_INVALID_STATE;strncpy_s(request->message,error.what(),_TRUNCATE);}catch(...){request->status=ERROR_UNHANDLED_EXCEPTION;}
    ReleaseSRWLockExclusive(&operationLock);return request->status;
}
BOOL WINAPI DllMain(HINSTANCE instance,DWORD reason,LPVOID){if(reason==DLL_PROCESS_ATTACH)DisableThreadLibraryCalls(instance);return TRUE;}
