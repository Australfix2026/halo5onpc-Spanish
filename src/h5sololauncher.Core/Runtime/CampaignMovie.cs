using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using H5SoloLauncher.Core.Content;
using H5SoloLauncher.Core.Preparation;
using H5SoloLauncher.Core.Storage;
using H5SoloLauncher.Core.Planning;

namespace H5SoloLauncher.Core.Runtime;
public sealed record CampaignMovieResult(string State,string? ConfigId=null,long Bytes=0,string? Code=null,string? Message=null,string? Details=null);
public sealed record EndingMovie(string Name,string CachePath,long Bytes,string Sha256);
public sealed record EndingMovies(int Format,EndingMovie[] Movies);
public static class CampaignMovie
{
    // H5-026: Guardians plays three pre-rendered movies that Forge does not ship (the trials scene, the ending and
    // the Legendary ending) and then the campaign credits. Without them the final mission skips a scene and the
    // ending never starts. They are optional extras: a cache without them plays as before.
    public static readonly string[] EndingNames=["cin_180_trials_60.bk2","cin_190_endgame_60.bk2","cin_195_legendary_60.bk2",Credits];
    // Forge ships its own file with this name (Forge's credits). The campaign's credits replace it in campaign sessions.
    public const string Credits="halo_5_credits_60.bk2";
    public const string EndingsManifest="game/movies/endings.json";

    // The story movies share the opening's format: Bink 2, 1920x1080, 29.97 fps (2997/100), flags 0x12 and nine
    // audio tracks. The credits use 30000/1001 fps, flags 0x10 and three tracks, like the movies Forge plays itself.
    private static bool SupportedHeader(string name,ReadOnlySpan<byte> header)
    {
        uint At(ReadOnlySpan<byte> bytes,int offset)=>BinaryPrimitives.ReadUInt32LittleEndian(bytes[offset..]);
        var credits=name==Credits;
        // The credits are an older Bink 2 revision (KB2g), which the same decoder plays.
        return (header[..4].SequenceEqual("KB2i"u8) || (credits && header[..4].SequenceEqual("KB2g"u8))) && At(header,8)>0 && At(header,20)==1920 && At(header,24)==1080 &&
            (credits ? At(header,28)==30000 && At(header,32)==1001 && At(header,36)==0x10 && At(header,40)==3
                     : At(header,28)==2997 && At(header,32)==100 && At(header,36)==0x12 && At(header,40)==9);
    }

    public static CampaignMovieResult PrepareEndings(string sourceRoot,string cacheRoot,IProgress<IndexProgress> progress,CancellationToken cancellation)
    {
        string? temporary=null;
        try
        {
            var root=CacheFolders.OpenExisting(cacheRoot).Root;var movies=new List<EndingMovie>();long total=0;
            foreach(var name in EndingNames)
            {
                var source=Path.Combine(sourceRoot,"bink",name);if(!File.Exists(source))throw new CacheException("CAMPAIGN_ENDING_MISSING","The dump has no "+name+" in its bink folder.");
                using var stream=File.OpenRead(source);var header=new byte[44];stream.ReadExactly(header);
                if(!SupportedHeader(name,header))throw new CacheException("CAMPAIGN_MOVIE_UNSUPPORTED",name+" uses a movie format that needs additional playback support.");
                stream.Position=0;progress.Report(new("Checking "+name,0,0));var sha=InputFiles.Digest(stream,cancellation);
                var relative="game/movies/"+sha.ToLowerInvariant()+"/"+name;var target=SafePaths.Child(root,relative);var reusable=false;
                if(File.Exists(target)){using var saved=File.OpenRead(target);reusable=saved.Length==stream.Length && InputFiles.Digest(saved,cancellation)==sha;}
                if(!reusable)
                {
                    if(new DriveInfo(Path.GetPathRoot(root)!).AvailableFreeSpace<stream.Length+128L*1024*1024)throw new CacheException("CAMPAIGN_MOVIE_SPACE","The cache drive needs more free space for "+name+".");
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);temporary=target+"."+Guid.NewGuid().ToString("N")+".tmp";stream.Position=0;
                    using(var output=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None,1024*1024))
                    {
                        var buffer=new byte[1024*1024];int read;while((read=stream.Read(buffer))>0){cancellation.ThrowIfCancellationRequested();output.Write(buffer,0,read);progress.Report(new("Copying "+name,checked((int)(output.Position/1048576)),checked((int)(stream.Length/1048576))));}output.Flush(true);
                    }
                    using(var verify=File.OpenRead(temporary))if(InputFiles.Digest(verify,cancellation)!=sha)throw new CacheException("CAMPAIGN_MOVIE_VERIFY",name+" failed verification after copying. Check the cache drive and retry.");
                    File.Move(temporary,target,true);temporary=null;
                }
                movies.Add(new(name,relative,stream.Length,sha));total+=stream.Length;
            }
            InputFiles.Write(root,EndingsManifest,JsonSerializer.SerializeToUtf8Bytes(new EndingMovies(1,movies.ToArray())));
            return new("Prepared",Bytes:total,Message:"The Guardians ending movies are cached and verified.");
        }
        catch(OperationCanceledException){return new("Paused",Message:"Ending movie preparation paused.");}
        catch(Exception error){CacheLog.TryWrite(cacheRoot,"Ending movies skipped: "+error.Message);return new("Failed",Code:error is CacheException known?known.Code:"CAMPAIGN_MOVIE_FAILED",Message:error.Message,Details:error.ToString());}
        finally{if(temporary is not null && File.Exists(temporary))File.Delete(temporary);}
    }

    // The cached ending movies whose files are present with the recorded size. Play hands them to the movie
    // helper, which verifies each SHA-256 inside Forge before using it. Anything unexpected means "no extras".
    public static EndingMovie[] ReadEndings(string cacheRoot)
    {
        try
        {
            if(!File.Exists(SafePaths.Child(cacheRoot,EndingsManifest)))return [];
            var manifest=InputFiles.Read<EndingMovies>(cacheRoot,EndingsManifest,64*1024);
            if(manifest.Format!=1 || manifest.Movies is null)return [];
            var result=new List<EndingMovie>();
            foreach(var movie in manifest.Movies)
            {
                if(movie is null || !EndingNames.Contains(movie.Name) || result.Any(x=>x.Name==movie.Name) || movie.Sha256 is not {Length:64} || movie.Sha256.Any(c=>!Uri.IsHexDigit(c)) ||
                   movie.CachePath!="game/movies/"+movie.Sha256.ToLowerInvariant()+"/"+movie.Name || movie.Bytes<=0)return [];
                var info=new FileInfo(SafePaths.Child(cacheRoot,movie.CachePath));if(!info.Exists || info.Length!=movie.Bytes)return [];
                result.Add(movie);
            }
            return result.ToArray();
        }
        catch(Exception error) when(error is IOException or UnauthorizedAccessException or JsonException or CacheException or ArgumentException){return [];}
    }

    public static CampaignMovieResult Prepare(InputRequest input,IProgress<IndexProgress> progress,CancellationToken cancellation)
    {
        string? temporary=null;
        try
        {
            var source=SourceDiscovery.Describe(input.SourceRoot);var cache=CacheFolders.Open(input.CacheRoot,source.Root,input.ForgeRoot);
            using var lease=new FileStream(SafePaths.Child(cache.Root,"index.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
            using var snapshot=new CatalogSnapshot(cache,source);BuildPlanStore.ReadVerified(cache,snapshot,input.PlanId);
            using var stream=File.OpenRead(SafePaths.Child(source.Root,"bink/cin_010_halsey_60.bk2"));
            var header=new byte[44];stream.ReadExactly(header);
            if(!header.AsSpan(0,4).SequenceEqual("KB2i"u8) || stream.Length!=355451652 || BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(8))!=7966)
                throw new CacheException("CAMPAIGN_MOVIE_UNSUPPORTED","This dump uses an opening movie that needs additional playback support.");
            stream.Position=0;progress.Report(new("Checking the campaign opening movie",0,0));var sha=InputFiles.Digest(stream,cancellation);
            var relative="game/movies/"+sha.ToLowerInvariant()+"/cin_010_halsey_60.bk2";var target=SafePaths.Child(cache.Root,relative);var reusable=false;
            if(File.Exists(target)){using var saved=File.OpenRead(target);reusable=saved.Length==stream.Length && InputFiles.Digest(saved,cancellation)==sha;}
            if(!reusable)
            {
                if(new DriveInfo(Path.GetPathRoot(cache.Root)!).AvailableFreeSpace<stream.Length+128L*1024*1024)throw new CacheException("CAMPAIGN_MOVIE_SPACE","The cache drive needs another 470 MiB free for the opening movie.");
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);temporary=target+"."+Guid.NewGuid().ToString("N")+".tmp";stream.Position=0;
                using(var output=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None,1024*1024))
                {
                    var buffer=new byte[1024*1024];int read;while((read=stream.Read(buffer))>0){cancellation.ThrowIfCancellationRequested();output.Write(buffer,0,read);progress.Report(new("Copying the campaign opening movie",checked((int)(output.Position/1048576)),checked((int)(stream.Length/1048576))));}output.Flush(true);
                }
                using(var verify=File.OpenRead(temporary))if(InputFiles.Digest(verify,cancellation)!=sha)throw new CacheException("CAMPAIGN_MOVIE_VERIFY","The opening movie failed verification after copying. Check the cache drive and retry.");
                File.Move(temporary,target,true);temporary=null;
            }
            using var wire=new MemoryStream();using var writer=new BinaryWriter(wire,Encoding.UTF8,true);
            void Text(string value){var bytes=Encoding.UTF8.GetBytes(value);writer.Write(bytes.Length);writer.Write(bytes);}
            writer.Write(0x564d3548u);writer.Write(1);Text(input.PackageFullName);Text(cache.Root);Text(relative);writer.Write(stream.Length);writer.Write(32);writer.Write(Convert.FromHexString(sha));writer.Flush();
            var bytes=wire.ToArray();var id=InputFiles.Hash(bytes);InputFiles.Write(cache.Root,InputFiles.PathFor("movie-config",id,".bin"),bytes);
            return new("Prepared",id,stream.Length,Message:"The campaign opening movie is cached and verified.");
        }
        catch(OperationCanceledException){return new("Paused",Message:"Opening movie preparation paused.");}
        catch(Exception error){return new("Failed",Code:error is CacheException known?known.Code:"CAMPAIGN_MOVIE_FAILED",Message:error.Message,Details:error.ToString());}
        finally{if(temporary is not null && File.Exists(temporary))File.Delete(temporary);}
    }
}
