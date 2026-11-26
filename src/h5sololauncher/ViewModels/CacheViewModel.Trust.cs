using System.IO;
using H5SoloLauncher.Core.Runtime;

namespace H5SoloLauncher.ViewModels;

public sealed partial class CacheViewModel
{
    public bool CanForgetVerifiedFiles => CanChoose && Directory.Length > 0;

    /// <summary>Removes the record of previously verified files so the next Play re-hashes every file inside Forge.</summary>
    public void ForgetVerifiedFiles()
    {
        if (!CanForgetVerifiedFiles) return;
        try
        {
            notice = ContentTrust.Forget(Directory)
                ? "The next Play will fully re-check every game file inside Forge."
                : "No earlier verification record exists; the next Play already checks every game file.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or H5SoloLauncher.Core.CacheException)
        {
            notice = "Couldn't clear the verification record: " + error.Message;
        }
        Refresh();
    }
}
