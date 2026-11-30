using System.Runtime.InteropServices;
using System.Windows;
using H5SoloLauncher.Services;

namespace H5SoloLauncher;

/// <summary>The launcher's message window, in the launcher's own look (used for unexpected errors).</summary>
public partial class MessageWindow : Window
{
    public MessageWindow(string heading, string body, string? details)
    {
        InitializeComponent();
        WindowPlacement.Attach(this);
        Title = $"{UiText.T("Title")} · {LauncherVersion.ReleaseName}";
        Heading.Text = heading.ToUpper(System.Globalization.CultureInfo.GetCultureInfo("es-ES"));
        Body.Text = body;
        CopyButton.Content = UiText.T("CopyDetails");
        CloseButton.Content = UiText.T("Close");
        if (string.IsNullOrWhiteSpace(details)) { DetailsCard.Visibility = Visibility.Collapsed; CopyButton.Visibility = Visibility.Collapsed; }
        else Details.Text = details;
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(Details.Text); Feedback.Text = UiText.T("Copied"); }
        catch (ExternalException) { Feedback.Text = UiText.T("ErrGenericHint"); }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
