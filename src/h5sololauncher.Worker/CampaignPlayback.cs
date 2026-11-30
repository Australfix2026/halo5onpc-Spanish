using System.Text;
using System.Text.Json;
using H5SoloLauncher.Core;
using H5SoloLauncher.Core.Preparation;
using H5SoloLauncher.Core.Runtime;
using H5SoloLauncher.Core.Storage;

namespace H5SoloLauncher.Worker;
internal static class CampaignPlayback
{
    public static CampaignPlayResult Run(CampaignPlayRequest request,IProgress<IndexProgress> progress,CancellationToken cancellation)
    {
        var phase="Checking the prepared cache";int? pid=null;var details=new StringBuilder();
        void Begin(string next){cancellation.ThrowIfCancellationRequested();phase=next;progress.Report(new(next,0,0));details.AppendLine(next);PlayLog.Write(new{phase,pid});}
        void Require(string state,string expected,string? code,string? message,string? diagnostic=null){if(state=="Paused")throw new OperationCanceledException(cancellation);if(state!=expected)throw new PlayFailure(code??"CAMPAIGN_PLAY_FAILED",message??"Campaign startup could not finish.",diagnostic);}
        void Record<T>(T value){details.AppendLine(JsonSerializer.Serialize(value));PlayLog.Write(value);}
        try
        {
            Begin(phase);var locations=request.Locations;var cache=PlayableCache.Read(locations.CacheRoot,locations.ForgeRoot,locations.PackageFullName,request.PreparedId);
            // Several local builds share version 0.12.0; record the exact build, cache and voice language for diagnosis.
            var build=System.Reflection.Assembly.GetExecutingAssembly().GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute),false).OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion??"unknown";
            Record(new{eventName="Session",build,launcher=AppContext.BaseDirectory,cache=cache.Root,playable=cache.Id,language=cache.Manifest.Language});
            // Checks the launcher made before starting Forge: its own version, the Windows language comparison and the save backup.
            var options=request.Options??new PlayOptions();
            Record(new{eventName="Play options",options.PrecompileGraphics,options.ReleaseMenusOnExit,options.KeyFix,deformationOptions=options.DeformationOptions|Measurements.DeformationOptions,uiOptions=options.UiOptions});
            if(request.Preflight is {} preflight)Record(new{eventName="Preflight",preflight.LauncherVersion,preflight.LanguageCheck,preflight.WindowsLanguage,preflight.ExpectedWindowsLanguage,preflight.ContinuedDespiteLanguage,preflight.Backup,preflight.BackupPath,preflight.BackupMessage});
            details.AppendLine(CacheMaintenance.Pending(cache.Root,locations.ForgeRoot,locations.PackageFullName));
            using var lease=new FileStream(SafePaths.Child(cache.Root,"index.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
            // Files verified in full by an earlier session are re-checked by identity and NTFS change number instead of re-hashed.
            var trusted=ContentTrust.Load(cache.Root,cache.Manifest.Files);details.AppendLine($"Previously verified files offered to Forge: {trusted.Count}/{cache.Manifest.Files.Length}");
            var runtime=PlayableCache.Resolve(cache,trusted);var ready=runtime.Prepared;
            Begin("Allowing Forge to read the cache");ForgeCacheAccess.GrantRead(new("",cache.Root,locations.ForgeRoot,locations.PackageFullName,ready.SourcePlanId,true),cancellation);
            var input=new InputRequest("",cache.Root,locations.ForgeRoot,locations.PackageFullName,ready.SourcePlanId);
            string Config(string category,string id)=>PreparedCampaignStore.ConfigPath(input.CacheRoot,category,id);
            Begin("Starting Forge");var launch=WindowsForgeLaunch.Run(new(input.ForgeRoot,input.PackageFullName),progress,cancellation);Record(launch);Require(launch.State,"Running",launch.Code,launch.Message,launch.Details);pid=launch.ProcessId;
            using var execution=WindowsPackageExecution.Acquire(PackageTarget.Forge(input.ForgeRoot,input.PackageFullName));
            var running=PackageTarget.Forge(input.ForgeRoot,input.PackageFullName).Find()??throw new CacheException("FORGE_NOT_RUNNING","Forge closed during startup.");
            if(CampaignMenuRuntime.IsReady(input.ForgeRoot,input.PackageFullName,ready.MenuConfigId,cancellation)){
                details.AppendLine(CampaignWatch.Check(request,ready,cancellation));
                Begin("Showing Forge");Record(ForgePresentation.Run(input.ForgeRoot,input.PackageFullName,true,cancellation));
                return new("Ready","Game","Your campaign session is already running in Forge.",pid,Details:$"Play log: {PlayLog.PathName}\n{details}",ProcessCreated:running.Created);
            }
            Begin("Continuing through the title screen");var title=TitleAutomation.Run(new(input.ForgeRoot,input.PackageFullName),progress,cancellation);Record(title);Require(title.State,"MainMenu",title.Code,title.Message,title.Details);
            Begin("Registering campaign missions");using(var registry=new CampaignRegistry(input.ForgeRoot,input.PackageFullName,input.CacheRoot))PlayableCache.Register(cache,registry,progress,cancellation);
            Begin("Checking campaign files inside Forge");var checkStarted=DateTime.UtcNow;using(var content=new CampaignContentRuntime(input.ForgeRoot,input.PackageFullName))content.Activate(runtime.ContentPath,runtime.ContentId,progress,cancellation);
            // Forge now holds every verified file open without write sharing, so the recorded fingerprints describe the verified bytes.
            try{var saved=ContentTrust.Save(cache.Root,cache.Manifest.Files);Record(new{eventName="Content check",seconds=Math.Round((DateTime.UtcNow-checkStarted).TotalSeconds,1),offered=trusted.Count,recorded=saved});}
            catch(Exception error) when(error is IOException or UnauthorizedAccessException){Record(new{eventName="Content check",seconds=Math.Round((DateTime.UtcNow-checkStarted).TotalSeconds,1),offered=trusted.Count,recordError=error.Message});}
            // Install controls while still at the original main menu. Menu publication loads the artwork required by UI retention.
            Begin("Preparing campaign controls");var controls=CampaignControlsRuntime.Run(input.ForgeRoot,input.PackageFullName,true,cancellation);Record(controls);if(controls.Phase!=1)throw new CacheException("CAMPAIGN_CONTROLS_NOT_READY","Campaign controls are not ready. Restart Forge.");
            Begin("Preparing the campaign menu");CampaignMenuRuntime.Activate(input.ForgeRoot,input.PackageFullName,Config("menu-config",ready.MenuConfigId),ready.MenuConfigId,progress,cancellation);
            Begin("Preparing campaign rendering");var renderer=CampaignRendererRuntime.Run(input.ForgeRoot,input.PackageFullName,true,cancellation);Record(renderer);if(renderer.Phase!=1 || renderer.Fault!=0)throw new CacheException("CAMPAIGN_RENDERER_NOT_READY","Campaign rendering is not ready. Restart Forge.");
            var deformation=CampaignDeformationRuntime.Run(input.ForgeRoot,input.PackageFullName,true,cancellation,options:options.DeformationOptions|Measurements.DeformationOptions);Record(deformation);if(Measurements.Name!=null)Record(new{eventName="Experiment",name=Measurements.Name,detail="Pipeline creations are timed; see diag/pso.csv."});if(deformation.Phase!=1 || deformation.Errors!=0)throw new CacheException("CAMPAIGN_DEFORMATION_NOT_READY","Facial animation is not ready. Restart Forge.");
            Begin("Preparing pause menus");var ui=CampaignUiRuntime.Run(input.ForgeRoot,input.PackageFullName,Config("ui-residency",ready.UiConfigId),ready.UiConfigId,true,cancellation,options.UiOptions);Record(ui);if(ui.Phase!=1 || ui.Rejected!=0)throw new CacheException("CAMPAIGN_UI_NOT_READY","Required menu assets are not ready. Restart Forge.");
            Begin("Registering campaign audio");CampaignAudioStatus audio;
            try{audio=CampaignAudioRuntime.Run(input.ForgeRoot,input.PackageFullName,true,cancellation);}
            catch(CacheException error) when(error.Code=="CAMPAIGN_AUDIO_FAILED" && error.Message.Contains("Wwise result 22",StringComparison.Ordinal))
            {
                // AK_InvalidLanguage: Forge follows the first Windows display/preferred language, which differs from this cache's voices (H5-010).
                throw new CacheException("CAMPAIGN_AUDIO_LANGUAGE",$"Forge is running in a different voice language than this cache ({cache.Manifest.Language}). Put {(cache.Manifest.Language.StartsWith("Spanish",StringComparison.Ordinal)?"Español (México)":"English (United States)")} first in Windows Settings > Time & Language > Language, sign out or restart Forge, then use Play again.");
            }Record(audio);if(audio.Phase!=2 || audio.Result!=1)throw new CacheException("CAMPAIGN_AUDIO_NOT_READY","Campaign audio is not ready. Restart Forge.");
            Begin("Preparing the opening movie");var movie=CampaignMovieRuntime.Run(input.ForgeRoot,input.PackageFullName,Config("movie-config",ready.MovieConfigId),ready.MovieConfigId,true,cancellation);Record(movie);
            Begin("Preparing display settings");var display=CampaignDisplayRuntime.Run(input.ForgeRoot,input.PackageFullName,Config("display-config",ready.DisplayConfigId),ready.DisplayConfigId,true,cancellation);Record(display);
            Begin("Preparing mission completion");var completion=CampaignCompletionRuntime.Run(input.ForgeRoot,input.PackageFullName,Config("completion-config",ready.CompletionConfigId),ready.CompletionConfigId,1,cancellation);Record(completion);if(completion.Phase!=1)throw new CacheException("CAMPAIGN_COMPLETION_NOT_READY","Mission completion is not ready. Restart Forge.");
            // H5-014: the menu helper links to the completion helper's "leaving the mission" signal on a status request.
            if(options.ReleaseMenusOnExit){var linked=CampaignUiRuntime.Run(input.ForgeRoot,input.PackageFullName,Config("ui-residency",ready.UiConfigId),ready.UiConfigId,false,cancellation);Record(new{eventName="Menu release link",linked.Message,linked=CampaignUiRuntime.LinkedToCompletion(linked)});}
            Begin("Opening Solo");var soloOpened=true;
            // If the player already left Forge's main menu, everything else is ready; don't fail the whole start
            // (which also skipped monitoring and its suspension guard). Ask them to open Solo themselves instead.
            try{CampaignMenuRuntime.Activate(input.ForgeRoot,input.PackageFullName,Config("menu-config",ready.MenuConfigId),ready.MenuConfigId,progress,cancellation,true);}
            // Opening Solo is a convenience: if Forge does not get there (the helper gives Forge's own menu back), the
            // campaign is still ready and the player opens Solo by hand.
            // 29/11: "Forge's menu changed during campaign menu setup" here failed the whole Play, so the watcher never
            // started. The campaign menu is already published at this point; any Solo problem only means "open it yourself".
            catch(CacheException error) when(error.Code is not ("FORGE_NOT_RUNNING" or "FORGE_PROCESS_CHANGED")){soloOpened=false;Record(new{eventName="Solo not opened automatically",reason=error.Message});}
            Begin("Showing Forge");Record(ForgePresentation.Run(input.ForgeRoot,input.PackageFullName,true,cancellation));
            return new("Ready","Solo",soloOpened?"Solo is ready in Forge. Choose an available mission, set your difficulty and start.":"Campaign is ready in Forge. Return to the main menu and open Solo to choose a mission.",pid,Details:$"Play log: {PlayLog.PathName}\n{details}",ProcessCreated:running.Created);
        }
        catch(OperationCanceledException){return new("Paused",phase,"Startup paused. Close Forge before trying again if setup was interrupted.",pid,Details:details.ToString());}
        catch(PlayFailure error){PlayLog.Write(new{phase,error.Code,error.Message,error.Details});return new("Failed",phase,error.Message,pid,error.Code,details+"\n"+error.Details);}
        catch(Exception error){PlayLog.Write(new{phase,error=error.ToString()});return new("Failed",phase,error.Message,pid,error is CacheException known?known.Code:"CAMPAIGN_PLAY_FAILED",details+"\n"+error);}
    }
    private sealed class PlayFailure(string code,string message,string? details):Exception(message){public string Code=>code;public string? Details=>details;}
}
