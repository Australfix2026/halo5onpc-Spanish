using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using H5SoloLauncher.Services;
using H5SoloLauncher.ViewModels;

namespace H5SoloLauncher;

public partial class MainWindow : Window
{
    private readonly LauncherScreen screen;
    private readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool closing;
    private bool closeAllowed;
    private MainWindowViewModel viewModel => screen.Main;

    public MainWindow(LauncherScreen screen)
    {
        InitializeComponent();
        WindowPlacement.Attach(this);
        this.screen = screen;
        DataContext = screen;
        clock.Tick += (_, _) => screen.RefreshTimer();
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        Loaded -= Window_Loaded;
        clock.Start();
        await screen.InitializeAsync();
    }

    // ---- Main view ----
    private async void Play_Click(object sender, RoutedEventArgs e)
    { if (viewModel.Cache is not null) await viewModel.Cache.PrimaryAsync(); }
    private void Cancel_Click(object sender, RoutedEventArgs e) => viewModel.Cache?.Pause();
    private async void PlayAnyway_Click(object sender, RoutedEventArgs e)
    { if (viewModel.Cache is not null) await viewModel.Cache.ContinueDespiteLanguageAsync(); }
    private void DismissLanguage_Click(object sender, RoutedEventArgs e) => viewModel.Cache?.DismissLanguageWarning();
    private void OpenLanguages_Click(object sender, RoutedEventArgs e) => Open("ms-settings:regionlanguage");
    private void FindHalo_Click(object sender, RoutedEventArgs e) => Open("ms-windows-store://pdp/?PFN=Microsoft.Tomp_8wekyb3d8bbwe");
    private void NewCache_Click(object sender, RoutedEventArgs e) => screen.ShowWizard();
    private void Options_Click(object sender, RoutedEventArgs e) => screen.ShowOptions();
    private void Back_Click(object sender, RoutedEventArgs e) => screen.ShowMain();
    private void OpenBackups_Click(object sender, RoutedEventArgs e)
    {
        var folder = viewModel.Cache?.BackupsFolder;
        if (string.IsNullOrEmpty(folder)) return;
        System.IO.Directory.CreateDirectory(folder);
        Open(folder);
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        if (!viewModel.CanCopy) return;
        try { Clipboard.SetText(viewModel.Details); viewModel.SetCopyFeedback(UiText.T("Copied")); }
        catch (ExternalException) { viewModel.SetCopyFeedback(UiText.T("ErrGenericHint")); }
    }

    // ---- Options ----
    private void FullCheck_Click(object sender, RoutedEventArgs e) => viewModel.Cache?.ForgetVerifiedFiles();
    private void ClearGraphics_Click(object sender, RoutedEventArgs e) => screen.ClearLearnedGraphics();
    private async void Check_Click(object sender, RoutedEventArgs e) => await viewModel.CheckAsync();
    private async void StartForge_Click(object sender, RoutedEventArgs e) => await viewModel.StartForgeAsync();
    private async void Prepare_Click(object sender, RoutedEventArgs e)
    { if (viewModel.Cache is not null) await viewModel.Cache.PrepareAsync(); }
    private async void RecheckCampaign_Click(object sender, RoutedEventArgs e)
    { if (viewModel.CanRecheckCampaignFolder) await viewModel.Campaign.CheckAsync(viewModel.Campaign.Directory); }
    private void ShowPlan_Click(object sender, RoutedEventArgs e) => Reveal(viewModel.Cache?.CanOpenPlan == true ? viewModel.Cache.PlanPath : null);
    private void ShowForgeReport_Click(object sender, RoutedEventArgs e) => Reveal(viewModel.Cache?.CanOpenForgeReport == true ? viewModel.Cache.ForgeReportPath : null);
    private void ShowInputs_Click(object sender, RoutedEventArgs e) => Reveal(viewModel.Cache?.CanOpenInputs == true ? viewModel.Cache.InputManifestPath : null);

    private async void ChooseCampaign_Click(object sender, RoutedEventArgs e)
    {
        if (!viewModel.CanChooseCampaignFolder) return;
        var dialog = new OpenFolderDialog { Title = UiText.T("OptDump"), Multiselect = false };
        try { if (dialog.ShowDialog(this) == true) await viewModel.Campaign.CheckAsync(dialog.FolderName); }
        catch (Exception exception) { viewModel.SetCopyFeedback(exception.Message); }
    }

    // ---- Wizard ----
    private async void ChooseCache_Click(object sender, RoutedEventArgs e)
    {
        if (viewModel.Cache?.CanChoose != true) return;
        var picker = new OpenFolderDialog { Title = UiText.T("Wiz2"), Multiselect = false };
        try { if (picker.ShowDialog(this) == true) await screen.ChooseCacheAsync(picker.FolderName); }
        catch (Exception exception) { viewModel.SetCopyFeedback(exception.Message); }
    }
    private void WizardNext_Click(object sender, RoutedEventArgs e) => screen.WizardNext();
    private void WizardBack_Click(object sender, RoutedEventArgs e) => screen.WizardBack();
    private async void WizardPrepare_Click(object sender, RoutedEventArgs e) => await screen.WizardPrepareAsync();

    // ---- Helpers ----
    private void Open(string target)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Exception exception) { viewModel.SetCopyFeedback(exception.Message); }
    }
    private void Reveal(string? path)
    {
        if (string.IsNullOrEmpty(path) || !System.IO.File.Exists(path)) return;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe") { UseShellExecute = true, Arguments = "/select,\"" + path + "\"" }); }
        catch (Exception exception) { viewModel.SetCopyFeedback(exception.Message); }
    }

    private void Window_Closed(object? sender, EventArgs e) { clock.Stop(); viewModel.Campaign.Cancel(); }

    // Same closing rules as before: wait for a startup to stop, and pause indexing before closing.
    private async void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (closeAllowed) return;
        if (closing) { e.Cancel = true; return; }
        if (viewModel.IsStartingForge)
        {
            e.Cancel = true; closing = true;
            await viewModel.StopForgeStartupAndWaitAsync();
            closeAllowed = true; Close(); return;
        }
        if (viewModel.Cache?.IsBusy != true) return;
        e.Cancel = true;
        if (!viewModel.Cache.IsIndexing) return;
        closing = true;
        await viewModel.Cache.PauseAndWaitAsync();
        closeAllowed = true;
        Close();
    }
}
