using System.Text.Json;
using H5SoloLauncher.Core.Storage;
namespace H5SoloLauncher.Worker;
internal static class PlayLog
{
    public const int MaximumEntry=32768;
    public static string PathName=>Path.Combine(LauncherLogs.Directory,"play.log");
    // Cutting the serialized text left an invalid JSON line; keep a valid envelope with the start of the entry instead.
    internal static string Format<T>(T entry)
    {
        var text=JsonSerializer.Serialize(entry);if(text.Length<=MaximumEntry)return text;
        return JsonSerializer.Serialize(new{truncated=true,length=text.Length,head=text[..(MaximumEntry/2)]});
    }
    public static void Write<T>(T entry)
    {
        try{
            var path=PathName;var root=Path.GetDirectoryName(path)!;SafePaths.NoLinks(root);Directory.CreateDirectory(root);SafePaths.NoLinks(path);
            if(File.Exists(path) && new FileInfo(path).Length>4*1024*1024)File.Move(path,SafePaths.Child(root,"play.previous.log"),true);
            var text=Format(entry);
            File.AppendAllText(path,$"{DateTimeOffset.UtcNow:O} {text}{Environment.NewLine}");
        }catch(Exception){ /* A logging failure must not replace the game result. */ }
    }
}
