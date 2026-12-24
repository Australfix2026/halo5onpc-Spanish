using System.Diagnostics;
using System.Text.Json;
using H5SoloLauncher.Core;
using H5SoloLauncher.Core.Runtime;
namespace H5SoloLauncher.Worker;
internal static class CampaignWatch
{
    internal static readonly TimeSpan StatusInterval=TimeSpan.FromMinutes(5);
    /// <summary>H5-014 option B (repair the campaign menu in the same Forge after a mission). Off: option A closes Forge.</summary>
    internal const bool RepairMenuAfterMission=false;
    /// <param name="movieFailures">Monitoring only (H5-028): a failed movie helper is logged once and does not end the check.
    /// Without it (Play on an already running Forge) a movie failure still fails the check, as before.</param>
    internal static string Check(CampaignPlayRequest request,PreparedCampaign ready,CancellationToken cancellation,MovieFailureWatch? movieFailures=null)
    {
        var input=request.Locations;
        string Config(string category,string id)=>PreparedCampaignStore.ConfigPath(input.CacheRoot,category,id);
        var content=CampaignContentRuntime.Check(input.ForgeRoot,input.PackageFullName,cancellation);
        var renderer=CampaignRendererRuntime.Run(input.ForgeRoot,input.PackageFullName,false,cancellation);
        var deformation=CampaignDeformationRuntime.Run(input.ForgeRoot,input.PackageFullName,false,cancellation);
        var ui=CampaignUiRuntime.Run(input.ForgeRoot,input.PackageFullName,Config("ui-residency",ready.UiConfigId),ready.UiConfigId,false,cancellation);
        CampaignMovieStatus ReadMovie()=>CampaignMovieRuntime.Run(input.ForgeRoot,input.PackageFullName,Config("movie-config",ready.MovieConfigId),ready.MovieConfigId,false,cancellation);
        var movie=movieFailures is null?ReadMovie():movieFailures.Read(ReadMovie);
        var completion=CampaignCompletionRuntime.Run(input.ForgeRoot,input.PackageFullName,Config("completion-config",ready.CompletionConfigId),ready.CompletionConfigId,0,cancellation);
        var audio=CampaignAudioRuntime.Run(input.ForgeRoot,input.PackageFullName,false,cancellation);
        var controls=CampaignControlsRuntime.Run(input.ForgeRoot,input.PackageFullName,false,cancellation);
        var display=CampaignDisplayRuntime.Run(input.ForgeRoot,input.PackageFullName,Config("display-config",ready.DisplayConfigId),ready.DisplayConfigId,false,cancellation);
        if(content!=4 || renderer.Phase!=1 || deformation.Phase!=1 || deformation.Errors!=0 || !CampaignUiRuntime.Healthy(ui) || !MovieFailureWatch.Healthy(movie,movieFailures is not null) || completion.Phase==0 || audio.Phase!=2 || audio.Result!=1 || controls.Phase!=1 || display.Phase!=2)
            throw new CacheException("CAMPAIGN_SESSION_INCOMPLETE","This Forge session has incomplete campaign support. Close Forge and use Play again.");
        return JsonSerializer.Serialize(new{content,renderer,deformation,ui,movie,completion,audio,controls,display});
    }
    /// <summary>
    /// H5-014 option B. Forge is back on its main menu after a mission, with the campaign changes lost. Wait for the menu
    /// to settle, then: resolve the retained pause-menu set again, point the mission report at the launcher's again,
    /// publish the campaign menu again and open Solo. Each step and the menu's state before and after go to play.log.
    /// Returns false (and logs why) when the menu cannot be repaired; the caller then closes Forge.
    /// </summary>
    internal static bool RepairAfterMission(CampaignPlayRequest request,PreparedCampaign ready,Process process,IProgress<IndexProgress> progress,CancellationToken cancellation)
    {
        var input=request.Locations;string Config(string category,string id)=>PreparedCampaignStore.ConfigPath(input.CacheRoot,category,id);
        var menuConfig=Config("menu-config",ready.MenuConfigId);var uiConfig=Config("ui-residency",ready.UiConfigId);var completionConfig=Config("completion-config",ready.CompletionConfigId);
        var step="Waiting for the main menu";
        try{
            progress.Report(new("Preparing the campaign menu again",0,0));
            // 1. The menu must be on screen and stable (the probe only saw the load finish).
            var began=DateTime.UtcNow;string before="";var steady=0;
            while(true){
                if(process.HasExited)return false;
                try{before=CampaignMenuRuntime.Describe(input.ForgeRoot,input.PackageFullName,menuConfig,ready.MenuConfigId,cancellation);}
                catch(CacheException error){before=error.Message;}
                steady=before.Contains("menu=main_menu screen=1",StringComparison.Ordinal)?steady+1:0;
                if(steady>=2)break; // two looks one second apart
                if(DateTime.UtcNow-began>TimeSpan.FromSeconds(90))throw new CacheException("CAMPAIGN_MENU_REPAIR","Forge's main menu did not settle after the mission.");
                if(cancellation.WaitHandle.WaitOne(1000))cancellation.ThrowIfCancellationRequested();
            }
            PlayLog.Write(new{eventName="Menu after mission",state=before});
            // 2. Campaign menu first (pictures, hosts, Theater -> Solo) and Solo, as on Play. Live test 29/11: Forge kept
            //    our menu hosts but evicted the campaign pictures and rebuilt the menu definition (the Solo event had no
            //    transition: clicks sounded and did nothing). The retained pause-menu set includes those pictures, so it
            //    can only be resolved after this step.
            step="Publishing the campaign menu again";
            CampaignMenuRuntime.Repair(input.ForgeRoot,input.PackageFullName,menuConfig,ready.MenuConfigId,progress,cancellation);
            // The campaign menu is published. Solo is a convenience: if Forge does not get there, the player opens it.
            try{CampaignMenuRuntime.OpenSolo(input.ForgeRoot,input.PackageFullName,menuConfig,ready.MenuConfigId,progress,cancellation);}
            catch(CacheException error) when(!process.HasExited){PlayLog.Write(new{eventName="Solo not opened automatically after mission",reason=error.Message});}
            // 3. Pause menus: the same retained set on the reloaded menu (its assets can still be streaming in: retry).
            step="Resolving the pause menus again";CampaignUiStatus? ui=null;
            for(var attempt=1;;attempt++){
                try{ui=CampaignUiRuntime.Repair(input.ForgeRoot,input.PackageFullName,uiConfig,ready.UiConfigId,cancellation);break;}
                catch(CacheException error) when(attempt<6 && error.Message.Contains("missing or has a different version",StringComparison.Ordinal)){
                    PlayLog.Write(new{eventName="Menu repair retry",step,attempt,error=error.Message});
                    if(cancellation.WaitHandle.WaitOne(3000))cancellation.ThrowIfCancellationRequested();}
            }
            if(ui is null || ui.Phase!=1 || ui.Rejected!=0)throw new CacheException("CAMPAIGN_UI_FAILED",$"The pause menus were not resolved again ({ui?.Message}).");
            // 4. Mission report.
            step="Preparing the mission report again";
            var completion=CampaignCompletionRuntime.Run(input.ForgeRoot,input.PackageFullName,completionConfig,ready.CompletionConfigId,3,cancellation);
            if(completion.Phase==0)throw new CacheException("CAMPAIGN_COMPLETION_NOT_READY","Mission completion is not ready after the main menu reloaded.");
            string after;try{after=CampaignMenuRuntime.Describe(input.ForgeRoot,input.PackageFullName,menuConfig,ready.MenuConfigId,cancellation);}catch(CacheException error){after=error.Message;}
            PlayLog.Write(new{eventName="Campaign menu repaired after mission",ui=ui.Message,completion=completion.Message,state=after});
            progress.Report(new("Running in Forge",0,0));
            return true;
        }
        catch(OperationCanceledException){throw;}
        catch(Exception error){
            string state;try{state=CampaignMenuRuntime.Describe(input.ForgeRoot,input.PackageFullName,menuConfig,ready.MenuConfigId,cancellation);}catch(Exception again){state=again.Message;}
            PlayLog.Write(new{eventName="Campaign menu repair failed",step,error=error.ToString(),state});
            return false;
        }
    }
    private static void RecordForgeImage(Process process, long expectedCreation)
    {
        try
        {
            if (process.StartTime.ToFileTimeUtc() != expectedCreation || process.MainModule is not { } image)
                return;

            PlayLog.Write(new
            {
                eventName = "Forge image",
                processId = process.Id,
                processCreated = expectedCreation,
                imageBase = $"0x{image.BaseAddress.ToInt64():X}",
                imageSize = image.ModuleMemorySize,
                executable = Path.GetFileName(image.FileName)
            });
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
        {
            // Address diagnostics are optional. Failure must not stop the watcher or release its execution guard.
        }
    }

    public static CampaignPlayResult Run(CampaignWatchRequest request,IProgress<IndexProgress> progress,CancellationToken cancellation)
    {
        var last="";Process? process=null;
        try{
            var ready=PlayableCache.Resolve(PlayableCache.Read(request.Campaign.Locations.CacheRoot,request.Campaign.Locations.ForgeRoot,request.Campaign.Locations.PackageFullName,request.Campaign.PreparedId)).Prepared;
            var target=PackageTarget.Forge(request.Campaign.Locations.ForgeRoot,request.Campaign.Locations.PackageFullName);
            var expected=new H5SoloLauncher.Core.Forge.RunningForge(request.ProcessId,request.ProcessCreated);
            if(target.Find()!=expected)return new("Exited","Game","Forge has closed. Your prepared cache is ready for next time.");
            using var execution=WindowsPackageExecution.Acquire(target);
            process=Process.GetProcessById(expected.ProcessId);
            // Retain a handle while Forge is alive so Windows preserves its exit code.
            // GetProcessById alone only associates this object with a PID.
            try{_ = process.SafeHandle;}
            catch(InvalidOperationException) when(process.HasExited){}
            RecordForgeImage(process, expected.Created);
            // Each status check injects nine helper calls into Forge, which can stall its frame/input loop briefly
            // (felt as the reticle sticking every few seconds). Keep the UWP execution guard and the cheap
            // process-exit watch every 5 s, but query the helpers only every five minutes after the first check.
            var nextCheck=DateTime.MinValue;
            // H5-014: with "Arreglo al salir al menú", notice the return to Forge's main menu after a mission (read-only,
            // every 5 s). That menu no longer works, so Forge is closed on purpose and the player uses Play again.
            using var probe=request.Campaign.Options?.ReleaseMenusOnExit==true?ForgeMenuProbe.Open(process):null;
            var menuReturn=new FrontEndReturn();
            // H5-028: a failed movie helper is written to play.log once and monitoring goes on.
            var movieFailures=new MovieFailureWatch(entry=>PlayLog.Write(entry));
            while(!process.HasExited){
                cancellation.ThrowIfCancellationRequested();if(target.Find()!=expected)break;
                if(probe is not null){var (mode,status)=probe.Read();
                    if(menuReturn.Observe(mode,status)){
                        PlayLog.Write(new{eventName="Returned to main menu",request.ProcessId,nextMode=mode,status});
                        // Felipe chose option A on 29/11: Forge's main menu does not work after a mission, so close Forge and
                        // ask for Play. Option B (prepare the campaign again in the same Forge) worked by hand once but is
                        // not reliable yet; it stays here, switched off.
                        if(RepairMenuAfterMission && RepairAfterMission(request.Campaign,ready,process,progress,cancellation)){menuReturn=new FrontEndReturn();nextCheck=DateTime.UtcNow+StatusInterval;continue;}
                        if(cancellation.WaitHandle.WaitOne(1500))cancellation.ThrowIfCancellationRequested(); // let the menu load settle
                        try{if(!process.HasExited){process.Kill();process.WaitForExit(15000);}}
                        catch(Exception error) when(error is InvalidOperationException or System.ComponentModel.Win32Exception){PlayLog.Write(new{eventName="Close after mission failed",error=error.Message});}
                        PlayLog.Write(new{eventName="Forge closed after leaving the mission",request.ProcessId,closed=process.HasExited});
                        return new("Exited","Game","The mission ended and Forge was closed, because its main menu does not work after a mission. Use Play to choose another mission.",request.ProcessId,Code:"MISSION_LEFT",Details:$"Play log: {PlayLog.PathName}\n{last}");
                    }
                }
                if(request.InForgeChecks && DateTime.UtcNow>=nextCheck)
                {
                    string observed;
                    try{observed=Check(request.Campaign,ready,cancellation,movieFailures);}
                    catch(Exception error) when(error is not OperationCanceledException && process.HasExited){break;}
                    if(last!=observed){last=observed;PlayLog.Write(new{eventName="Runtime",request.ProcessId,status=observed});}
                    nextCheck=DateTime.UtcNow+StatusInterval;
                }
                progress.Report(new("Running in Forge",0,0));
                if(cancellation.WaitHandle.WaitOne(5000))cancellation.ThrowIfCancellationRequested();
                process.Refresh();
            }
            int? exit=null;
            if(process.HasExited){
                try{exit=process.ExitCode;}
                catch(InvalidOperationException){} // Forge may have closed before we acquired its handle.
            }
            PlayLog.Write(new{eventName="Forge exited",request.ProcessId,exit});
            if(exit is null)return new("Exited","Game","Forge is no longer being monitored. Its exit code is unavailable; the launcher cannot determine whether it crashed.",Code:"FORGE_EXIT_CODE_UNAVAILABLE",Details:$"Play log: {PlayLog.PathName}\n{last}");
            return exit==0?new("Exited","Game","Forge has closed. Your prepared cache is ready for next time.",Details:$"Play log: {PlayLog.PathName}\n{last}"):
                new("Failed","Game","Forge stopped unexpectedly. Your cache was kept. Copy details before trying Play again.",Code:"FORGE_EXITED_UNEXPECTEDLY",Details:$"Exit: {exit:x8}\nPlay log: {PlayLog.PathName}\n{last}");
        }catch(OperationCanceledException){return new("Detached","Game","Game monitoring stopped. Forge can keep running.");}
        catch(Exception error){PlayLog.Write(new{eventName="Runtime error",error=error.ToString()});return new("Failed","Game",error.Message,request.ProcessId,error is CacheException known?known.Code:"CAMPAIGN_RUNTIME_FAILED",$"Play log: {PlayLog.PathName}\n{last}\n{error}");}
        finally{process?.Dispose();}
    }
}
