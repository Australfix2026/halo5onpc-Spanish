using System.Buffers.Binary;
using System.Text;
using H5SoloLauncher.Core;

namespace H5SoloLauncher.Worker;

// Phase 1 = retaining; 3 = released after the mission was left ("Arreglo al salir al menú"); Message carries the helper's options and state.
public sealed record CampaignUiStatus(uint Phase,uint Assets,uint Rebound,uint Rejected,string Message="");
public static class CampaignUiRuntime
{
    public static CampaignUiStatus Run(string forgeRoot,string package,string configuration,string digest,bool activate,CancellationToken cancellation,byte options=0)
    {
        var target=PackageTarget.Forge(forgeRoot,package);var running=target.Find()??throw new CacheException("FORGE_NOT_RUNNING","Forge closed before native menu retention setup.");
        using var session=PackageProcessSession.Attach(target,"h5sololauncher.CampaignUi.dll","H5Ui",cancellation);
        var path=Encoding.Unicode.GetBytes(configuration+'\0');if(path.Length>4096 || digest.Length!=64 || digest.Any(c=>!Uri.IsHexDigit(c)))throw new CacheException("CAMPAIGN_UI_PATH","The native menu retention path or digest is invalid.");
        byte[] Call(uint operation)
        {
            if(target.Find()!=running)throw new CacheException("FORGE_PROCESS_CHANGED","Forge restarted during native menu retention setup.");
            var bytes=new byte[4720];W(bytes,0,0x52553548);W(bytes,4,1);W(bytes,8,operation);BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(16),running.Created);
            path.CopyTo(bytes,552);Encoding.ASCII.GetBytes(digest).CopyTo(bytes,4648);if(operation==1)bytes[4713]=options;var result=session.Call(bytes,cancellation);
            if(U(result,12)!=0){var end=Array.IndexOf(result,(byte)0,40,512);throw new CacheException("CAMPAIGN_UI_FAILED",Encoding.UTF8.GetString(result,40,(end<0?552:end)-40));}return result;
        }
        var observed=Call(0);if(activate && U(observed,24)==0)observed=Call(1);
        if(activate && U(observed,24)!=1)throw new CacheException("CAMPAIGN_UI_FAILED","Native menu retention did not finish. Restart Forge before retrying.");
        var end=Array.IndexOf(observed,(byte)0,40,512);
        return new(U(observed,24),U(observed,28),U(observed,32),U(observed,36),Encoding.UTF8.GetString(observed,40,(end<0?552:end)-40));
    }
    /// <summary>H5-014 option B: resolve the retained menu set again after Forge reloaded its main menu (operation 2).</summary>
    public static CampaignUiStatus Repair(string forgeRoot,string package,string configuration,string digest,CancellationToken cancellation)
    {
        var target=PackageTarget.Forge(forgeRoot,package);var running=target.Find()??throw new CacheException("FORGE_NOT_RUNNING","Forge closed.");
        using var session=PackageProcessSession.Attach(target,"h5sololauncher.CampaignUi.dll","H5Ui",cancellation);
        var path=Encoding.Unicode.GetBytes(configuration+'\0');if(path.Length>4096 || digest.Length!=64 || digest.Any(c=>!Uri.IsHexDigit(c)))throw new CacheException("CAMPAIGN_UI_PATH","The native menu retention path or digest is invalid.");
        var bytes=new byte[4720];W(bytes,0,0x52553548);W(bytes,4,1);W(bytes,8,2);BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(16),running.Created);
        path.CopyTo(bytes,552);Encoding.ASCII.GetBytes(digest).CopyTo(bytes,4648);var result=session.Call(bytes,cancellation);
        var end=Array.IndexOf(result,(byte)0,40,512);var message=Encoding.UTF8.GetString(result,40,(end<0?552:end)-40);
        if(U(result,12)!=0)throw new CacheException("CAMPAIGN_UI_FAILED",message);
        return new(U(result,24),U(result,28),U(result,32),U(result,36),message);
    }
    /// <summary>While playing: retaining with every asset intact, or released after leaving the mission (its assets then belong to Forge again).</summary>
    /// <summary>True once the menu helper reports the completion helper's leave counter ("leave=N" with N ≥ 0; -1 = not found).</summary>
    public static bool LinkedToCompletion(CampaignUiStatus status)=>System.Text.RegularExpressions.Regex.Match(status.Message,@"\bleave=(-?\d+)") is {Success:true} m && int.Parse(m.Groups[1].Value)>=0;
    public static bool Healthy(CampaignUiStatus status)=>status.Phase==3 || (status.Phase==1 && status.Rejected==0);
    private static uint U(byte[] bytes,int at)=>BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(at));
    private static void W(byte[] bytes,int at,uint value)=>BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(at),value);
}
