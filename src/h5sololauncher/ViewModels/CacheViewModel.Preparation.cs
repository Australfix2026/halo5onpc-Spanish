using System.IO;
using H5SoloLauncher.Core;
using H5SoloLauncher.Core.Preparation;
using H5SoloLauncher.Core.Storage;
using H5SoloLauncher.Core.Runtime;

namespace H5SoloLauncher.ViewModels;

public sealed partial class CacheViewModel
{
    // Off by default since 07/12/2026: the rebuild data (cache\inputs) is ~82 GB on top of the ~64 GB playable game.
    public bool KeepRebuildData { get; set; }
    /// <summary>Size of the rebuild data in the selected cache (0 when none or unknown).</summary>
    public long RebuildDataBytes { get; private set; }
    /// <summary>
    /// Saves the choice. On a prepared cache, turning it off schedules the launcher's own cleanup, which removes the
    /// rebuild data before the next Play (never while Forge runs); turning it back on before that cancels it.
    /// </summary>
    public async Task SetKeepRebuildDataAsync(bool value)
    {
        if (KeepRebuildData == value) return;
        KeepRebuildData = value; Refresh();
        try
        {
            await settings.SaveKeepRebuildDataAsync(value);
            if (preparedId is not null && HasDirectory && !IsBusy)
            {
                var root = Directory;
                await Task.Run(() => CacheCleanup.Schedule(root, value));
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or CacheException)
        {
            notice = error.Message; Refresh();
        }
    }
    private async Task MeasureRebuildDataAsync()
    {
        var root = Directory;
        RebuildDataBytes = HasDirectory ? await Task.Run(() => FolderBytes(Path.Combine(root, "inputs"))) : 0;
        Refresh();
    }
    private static long FolderBytes(string folder)
    {
        try { return System.IO.Directory.Exists(folder) ? new DirectoryInfo(folder).EnumerateFiles("*", SearchOption.AllDirectories).Sum(x => x.Length) : 0; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return 0; }
    }
    private PreparationResult? preparation;
    private CampaignPlayResult? playResult;
    private string? preparedId;
    private int readyRevision;
    private Task readyRefresh=Task.CompletedTask;
    private void RefreshPrepared(){var next=LoadPreparedAsync();readyRefresh=readyRefresh.IsCompleted?next:Task.WhenAll(readyRefresh,next);}
    public bool IsPlaying { get; private set; }
    public bool IsWatching { get; private set; }
    public bool IsWorking => IsBusy && !IsWatching;
    public bool IsPreparing { get; private set; }
    public bool CanPrepare => contextReady && CanChoose && HasDirectory && forgePackage.Length > 0 && worker is IPreparationWorker;
    public bool CanPrimary => CanChoose && HasDirectory && forgePackage.Length > 0 && (preparedId is not null || CanPrepare) && worker is ICampaignPlayWorker;
    public string PrimaryLabel => IsWatching?"Running":preparedId is null ? "Prepare & play" : "Play";
    public string PauseLabel => IsWatching?"Stop monitoring":IsPlaying ? "Stop waiting" : "Pause";
    public string PreparationStatus => IsStopping ? "Stopping after the current operation…" : IsBackingUp ? "Backing up campaign saves…" : IsWatching?"Running in Forge.":IsPreparing || IsPlaying ? progress?.Stage ?? "Preparing campaign…" : playResult is not null ? playResult.State switch {"Ready"=>"Solo is ready.","Exited"=>"Ready to play again.","Detached"=>"Game monitoring stopped.",_=>"Startup needs attention."} : preparation?.State switch
    {
        "Paused" => "Preparation paused.", "Failed" => "Preparation needs attention.",
        "Ready" => "Ready to play.",
        _ => preparedId is null?"Prepare Osiris through Guardians.":"Ready to play."
    };
    public string PreparationMessage => IsBackingUp ? "Copying Forge's saved data before Play. Forge starts right after." : IsPreparing || IsPlaying
        ? (progress?.Total > 0 ? $"{progress.Completed:N0} / {progress.Total:N0}\n{progress.File}" : progress?.File ?? "Completed stages are kept if you pause.")
        : playResult?.Message ?? preparation?.Message ?? (preparedId is null ? "Choose an existing playable cache, or choose a dump and cache destination to build one." : "Your cache is ready. No dump is needed to play. Play starts Forge and opens Solo automatically.");
    public string PreparationDetails => preparation is null ? string.Empty : $"Preparation: {preparation.State}\nStage: {preparation.Phase}\n{preparation.Message}\n" +
        $"Plan: {preparation.PlanId}\nNative modules: {preparation.NativeModuleId}\nNative schemas: {preparation.NativeSchemaId}\nEffective plan: {preparation.EffectivePlanId}\n" +
        $"Selected tags: {preparation.Tags}\nUnresolved identities: {preparation.Unresolved}\nPrepared cache: {preparation.PreparedId}\nError: {preparation.Code}\n{preparation.Details}\n";
    public string PlayDetails => $"Prepared cache: {preparedId}\n"+(playResult is null ? "" : $"Campaign startup: {playResult.State}\nStage: {playResult.Phase}\n{playResult.Message}\nProcess: {playResult.ProcessId}\nError: {playResult.Code}\n{playResult.Details}\n");
    private PrepareRequest Locations()=>new(source,Directory,forge,forgePackage,string.IsNullOrEmpty(SelectedLanguage)?"English(US)":SelectedLanguage,KeepRebuildData);
    private void ClearPrepared(){readyRevision++;preparation=null;playResult=null;preparedId=null;}
    private async Task LoadPreparedAsync()
    {
        if(!cacheReady || !HasDirectory || IsPreparing || IsPlaying || (!File.Exists(Path.Combine(Directory,"prepared.json")) && !File.Exists(Path.Combine(Directory,"playable.json"))))return;
        var revision=++readyRevision;var locations=Locations();
        try
        {
            var cache=await Task.Run(()=>PlayableCache.Open(locations.CacheRoot,locations.ForgeRoot,locations.PackageFullName));
            if(revision!=readyRevision || locations!=Locations() || IsPreparing || IsPlaying)return;
            preparedId=cache.Id;selectedLanguage=cache.Manifest.Language;Languages=[selectedLanguage];preparation=null;Refresh();
            await MeasureRebuildDataAsync();
        }
        catch(Exception error)
        {
            if(revision!=readyRevision)return;
            preparedId=null;preparation=new("Failed","Checking cache",error.Message,error is CacheException known?known.Code:"CACHE_CHECK_FAILED",error.ToString());Refresh();
        }
    }

    public Task PrimaryAsync()
    {
        if(!CanPrimary)return Task.CompletedTask;
        // Forge picks its voice language at startup; warn before anything starts it (preparation can start it too).
        if(!LanguageReadyForPlay())return Task.CompletedTask;
        active=PrepareAndPlayAsync();return active;
    }
    private async Task PrepareAndPlayAsync()
    {
        var revision=pauseRevision;
        await BackupBeforePlayAsync();
        if(preparedId is null)await PrepareCoreAsync();
        if(revision!=pauseRevision)return;
        if(preparedId is not null && CanPrimary)await PlayCoreAsync();
        if(revision!=pauseRevision)return;
        if(preparedId is not null && playResult is {State:"Ready",ProcessId:not null,ProcessCreated:not null} && worker is ICampaignWatchWorker watcher)
            // The watcher needs the Play options too: "Arreglo al salir al menú" turns on the repair after a mission (H5-014).
            await WatchCoreAsync(watcher,new(new(Locations(),preparedId,Options:PlayOptions()),playResult.ProcessId.Value,playResult.ProcessCreated.Value,InForgeChecks));
        // A startup that fails after Forge started (e.g. "Display setup requires the main menu") still leaves Forge
        // running and the player often keeps playing: keep the key fix (Alt, Shift, Caps Lock) until that Forge closes.
        else if(keyFix && playResult is {State:"Failed",ProcessId:int forge})_=KeysUntilExitAsync(forge);
    }
    private async Task KeysUntilExitAsync(int processId)
    {
        System.Diagnostics.Process? process=null;
        try{process=System.Diagnostics.Process.GetProcessById(processId);}catch(ArgumentException){return;}
        using(process)
        {
            using var keys=KeyboardFactory(processId);
            try{await process.WaitForExitAsync();}catch(InvalidOperationException){}
        }
    }
    private async Task WatchCoreAsync(ICampaignWatchWorker watcher,CampaignWatchRequest request)
    {
        stop=new();IsBusy=true;IsWatching=true;Refresh();
        using var keys=keyFix?KeyboardFactory(request.ProcessId):null;
        try{
            var result=await watcher.WatchAsync(request,new Progress<IndexProgress>(_=>{}),stop.Token);
            playResult=result with {Details=PlayDetails+"\n"+result.Details};
        }catch(OperationCanceledException){playResult=new("Detached","Game","Game monitoring stopped. Forge can keep running.",Details:PlayDetails);}
        catch(Exception error){playResult=new("Failed","Game",error.Message,Code:"CAMPAIGN_MONITOR_FAILED",Details:PlayDetails+"\n"+error);}
        finally{stop.Dispose();stop=null;IsBusy=false;IsWatching=false;IsStopping=false;Refresh();}
    }
    private async Task PlayCoreAsync()
    {
        if(preparedId is null || worker is not ICampaignPlayWorker player)return;
        stop=new();IsBusy=true;IsPlaying=true;IsStopping=false;playResult=null;progress=null;Refresh();
        try{playResult=await player.PlayAsync(new(Locations(),preparedId,Preflight(),PlayOptions()),new Progress<IndexProgress>(value=>{progress=value;Refresh();}),stop.Token);}
        catch(OperationCanceledException){playResult=new("Paused","Startup","Startup paused. Close Forge before trying again if setup was interrupted.");}
        catch(Exception error){playResult=new("Failed","Startup",error.Message,Code:error is CacheException known?known.Code:"CAMPAIGN_PLAY_FAILED",Details:error.ToString());}
        finally{stop.Dispose();stop=null;IsBusy=false;IsPlaying=false;IsStopping=false;progress=null;Refresh();}
    }
    public Task PrepareAsync()
    {
        if (!CanPrepare) return Task.CompletedTask;
        active = PrepareCoreAsync(); return active;
    }
    private async Task PrepareCoreAsync()
    {
        ClearPrepared();stop = new(); IsBusy = true; IsPreparing = true; IsStopping = false; notice = string.Empty; preparation = null; progress = null; Refresh();
        try
        {
            await settings.SaveKeepRebuildDataAsync(KeepRebuildData);
            preparation = await ((IPreparationWorker)worker).PrepareAsync(Locations(),
                new Progress<IndexProgress>(value => { progress = value; Refresh(); }), stop.Token);
            if(preparation.State=="Ready")preparedId=preparation.PreparedId;
            summary = await Task.Run(() => IndexCatalog.ReadSummary(Directory)); await LoadPlanAsync();
            FreeBytes = new DriveInfo(Path.GetPathRoot(Directory)!).AvailableFreeSpace;
            await MeasureRebuildDataAsync();
        }
        catch (Exception e) { preparedId=null;preparation = new("Failed", "Preparation", e.Message, e is CacheException known ? known.Code : "PREPARATION_FAILED", e.ToString()); }
        finally { stop.Dispose(); stop = null; IsBusy = false; IsPreparing = false; IsStopping = false; progress = null; Refresh(); }
    }
}
