using System.Runtime.InteropServices;
using LotusSound.Core.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace LotusSound.App;

/// <summary>
/// A version found by the automatic check (same flow as the Lotus): a dot on Configurações, a bar with "Atualizar agora"
/// and "Ver novidades". With "instalar sozinho" on: a 20 s notice the player can postpone, and never while a game or a
/// presentation is in full screen (it waits and tries again).
/// </summary>
public sealed partial class MainWindow
{
    private Func<Task>? installUpdate;
    private bool updatePostponed;

    public void OfferUpdate(string tag, Func<Task> install)
    {
        installUpdate = install;
        ShowUpdateDot(true);
        UpdateBar.Severity = InfoBarSeverity.Informational;
        UpdateBar.Title = string.Format(T("Update_Bar_Title"), tag);
        UpdateBar.Message = T("Update_Bar_Text");
        UpdateNow.Content = T("Update_Bar_Button");
        UpdateNow.IsEnabled = true;
        UpdateNews.Content = T("Update_Bar_News");
        UpdateNews.Visibility = Visibility.Visible;
        UpdateBar.IsOpen = true;
    }

    /// <summary>Automatic install: says it is about to install, waits 20 s; "Depois" or a full-screen game holds it back.</summary>
    public async Task<bool> AnnounceAutoInstallAsync(string tag, Func<Task> install)
    {
        if (FullScreenBusy()) return false;
        OfferUpdate(tag, install);
        updatePostponed = false;
        UpdateNews.Content = T("Update_Bar_Later");
        for (var left = 20; left > 0; left--)
        {
            UpdateBar.Message = string.Format(T("Update_Bar_Auto"), left);
            await Task.Delay(1000);
            if (updatePostponed || !UpdateBar.IsOpen) return true; // postponed: the bar stays as a normal offer
        }
        if (FullScreenBusy()) { UpdateBar.Message = T("Update_Bar_Text"); return false; }
        await RunUpdateAsync();
        return true;
    }

    private async void OnUpdateNow(object sender, RoutedEventArgs e) => await RunUpdateAsync();

    private void OnUpdateNews(object sender, RoutedEventArgs e)
    {
        if (UpdateNews.Content as string == T("Update_Bar_Later"))
        {
            updatePostponed = true;
            UpdateBar.Message = T("Update_Bar_Text");
            UpdateNews.Content = T("Update_Bar_News");
            return;
        }
        Nav.SelectedItem = Nav.MenuItems.OfType<NavigationViewItem>().FirstOrDefault(i => (string)i.Tag == Sections.Settings);
        if (views.TryGetValue(Sections.Settings, out var view) && view is Views.SettingsView settingsView) settingsView.ShowUpdates();
    }

    private async Task RunUpdateAsync()
    {
        if (installUpdate is null) return;
        updatePostponed = true;
        UpdateNow.IsEnabled = false;
        UpdateNews.Visibility = Visibility.Collapsed;
        UpdateBar.Message = T("Maint_Update_Downloading");
        await installUpdate();
        // Still here: the download or the SHA-256 check failed (the reason is in Configurações > Atualizações).
        UpdateBar.Severity = InfoBarSeverity.Warning;
        UpdateBar.Message = T("Update_Bar_Failed");
        UpdateNow.IsEnabled = true;
    }

    private void ShowUpdateDot(bool on)
    {
        foreach (var item in Nav.MenuItems.OfType<NavigationViewItem>().Where(i => (string)i.Tag == Sections.Settings))
            item.InfoBadge = on ? new InfoBadge { Style = (Style)Application.Current.Resources["AttentionDotInfoBadgeStyle"] } : null;
    }

    // Windows says whether something runs in full screen (a game, a presentation): then an install would interrupt it.
    [DllImport("shell32.dll")] private static extern int SHQueryUserNotificationState(out int state);

    private static bool FullScreenBusy() =>
        SHQueryUserNotificationState(out var state) == 0 && state is 2 or 3 or 4; // busy, Direct3D full screen, presentation
}
