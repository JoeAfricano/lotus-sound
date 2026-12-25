using LotusSound.Core.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace LotusSound.App.Views;

/// <summary>Configurações (M11): language, updates, Restaurar tudo and history. Restore and install always ask first.</summary>
public sealed partial class MaintenanceView : UserControl
{
    public MaintenanceView(MaintenanceViewModel viewModel)
    {
        ViewModel = viewModel;
        T = LotusSound.Core.Localization.TextCatalog.Resources.GetResourceSet(System.Globalization.CultureInfo.InvariantCulture, true, true)!
            .Cast<System.Collections.DictionaryEntry>().Select(d => (string)d.Key).Where(k => k.StartsWith("Maint_", StringComparison.Ordinal))
            .ToDictionary(k => k, k => viewModel.Text[k]);
        InitializeComponent();
        Loaded += (_, _) => ShowHistory();
    }

    public MaintenanceViewModel ViewModel { get; }
    public Dictionary<string, string> T { get; }

    public enum Part { Language, Updates, Safety }

    /// <summary>Configurações is split in parts: this view shows the language card, the updates card, or Restaurar tudo + history.</summary>
    public MaintenanceView Only(Part part)
    {
        LanguageCard.Visibility = part == Part.Language ? Visibility.Visible : Visibility.Collapsed;
        UpdateCard.Visibility = part == Part.Updates ? Visibility.Visible : Visibility.Collapsed;
        RestoreCard.Visibility = HistoryCard.Visibility = part == Part.Safety ? Visibility.Visible : Visibility.Collapsed;
        return this;
    }

    private void ShowHistory()
    {
        ViewModel.LoadHistory();
        HistoryEmpty.Visibility = ViewModel.History.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void OnRestore(object sender, RoutedEventArgs e)
    {
        var body = new StackPanel { Spacing = 8 };
        body.Children.Add(new TextBlock { Text = T["Maint_Restore_ConfirmIntro"], TextWrapping = TextWrapping.WrapWholeWords });
        foreach (var line in ViewModel.RestorePlan) body.Children.Add(new TextBlock { Text = "•  " + line, TextWrapping = TextWrapping.WrapWholeWords });
        body.Children.Add(new TextBlock { Text = T["Maint_Restore_ConfirmAdmin"], FontSize = 12, Opacity = 0.75, TextWrapping = TextWrapping.WrapWholeWords });
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, Title = T["Maint_Restore_Confirm"], Content = body,
            PrimaryButtonText = T["Maint_Restore_Go"], CloseButtonText = T["Maint_Restore_Cancel"], DefaultButton = ContentDialogButton.Close,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        await ViewModel.RestoreAsync();
        ShowHistory();
    }

    private async void OnCheck(object sender, RoutedEventArgs e) => await ViewModel.CheckAsync();

    private void OnOpenRelease(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Available?.Page is { } page && page.Host.EndsWith("github.com", StringComparison.OrdinalIgnoreCase))
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(page.ToString()) { UseShellExecute = true })?.Dispose();
    }

    private async void OnInstall(object sender, RoutedEventArgs e)
    {
        var path = await ViewModel.DownloadAsync();
        if (path is null) return;
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot, Title = T["Maint_Update_Confirm"], Content = T["Maint_Update_ConfirmText"],
            PrimaryButtonText = T["Maint_Update_Install"], CloseButtonText = T["Maint_Restore_Cancel"], DefaultButton = ContentDialogButton.Primary,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        Updater.Run(path);
    }
}
