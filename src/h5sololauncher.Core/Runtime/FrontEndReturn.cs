namespace H5SoloLauncher.Core.Runtime;

/// <summary>
/// H5-014: notices when Forge has gone back to its main menu after a campaign mission (Abandon, or the end of the
/// campaign). That reloaded menu no longer carries the launcher's campaign changes, so it does not respond and some
/// buttons close Forge; the watcher then closes Forge on purpose and asks the player to use Play again.
/// Fed with read-only samples of Forge's next-game mode (1 = campaign, 4 = front end) and its "map" status line.
/// </summary>
public sealed class FrontEndReturn
{
    public const string MainMenu = @"levels\ui\mainmenu\mainmenu";
    private bool sawCampaign;
    /// <summary>True once a campaign scenario was loaded and Forge has then finished loading the main menu.</summary>
    public bool Returned { get; private set; }

    public bool Observe(uint nextMode, string? status)
    {
        if (Returned) return true;
        if (status is null || !status.StartsWith("loaded ", StringComparison.Ordinal)) return false;
        var path = status["loaded ".Length..].Replace('/', '\\');
        var menu = path.EndsWith(MainMenu, StringComparison.OrdinalIgnoreCase);
        if (nextMode == 1 && !menu && path.Contains(@"levels\", StringComparison.OrdinalIgnoreCase)) sawCampaign = true;
        else if (sawCampaign && nextMode == 4 && menu) Returned = true;
        return Returned;
    }
}
