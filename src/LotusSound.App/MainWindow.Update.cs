using Microsoft.UI.Xaml;

namespace LotusSound.App;

/// <summary>The bar that offers a version found by the automatic check.</summary>
public sealed partial class MainWindow
{
    private Func<Task>? installUpdate;

    public void OfferUpdate(string tag, Func<Task> install)
    {
        installUpdate = install;
        UpdateBar.Title = string.Format(T("Update_Bar_Title"), tag);
        UpdateBar.Message = T("Update_Bar_Text");
        UpdateNow.Content = T("Update_Bar_Button");
        UpdateBar.IsOpen = true;
    }

    private async void OnUpdateNow(object sender, RoutedEventArgs e)
    {
        if (installUpdate is null) return;
        UpdateNow.IsEnabled = false;
        UpdateBar.Message = T("Maint_Update_Downloading");
        await installUpdate();
        // Still here: the download or the SHA-256 check failed (the reason is in Configurações > Atualizações).
        UpdateBar.Severity = Microsoft.UI.Xaml.Controls.InfoBarSeverity.Warning;
        UpdateBar.Message = T("Update_Bar_Failed");
        UpdateNow.IsEnabled = true;
    }
}
