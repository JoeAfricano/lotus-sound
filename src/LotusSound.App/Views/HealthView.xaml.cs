using LotusSound.Core.Eq;
using LotusSound.Core.Health;
using LotusSound.Core.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace LotusSound.App.Views;

/// <summary>Saúde (M10), the first part of Ajuda. Reads only; the games play sounds only when the user presses a button.</summary>
public sealed partial class HealthView : UserControl
{
    private readonly Func<EqPreset> currentPreset;
    private readonly Func<(string Html, string Json)> report;
    private readonly string reportsFolder;
    private bool loaded;

    public HealthView(HealthViewModel viewModel, Func<EqPreset> currentPreset, Func<(string Html, string Json)> report, string reportsFolder)
    {
        ViewModel = viewModel;
        this.currentPreset = currentPreset; this.report = report; this.reportsFolder = reportsFolder;
        T = LotusSound.Core.Localization.TextCatalog.Resources.GetResourceSet(System.Globalization.CultureInfo.InvariantCulture, true, true)!
            .Cast<System.Collections.DictionaryEntry>().Select(d => (string)d.Key).Where(k => k.StartsWith("Health_", StringComparison.Ordinal))
            .ToDictionary(k => k, k => viewModel.Text[k]);
        InitializeComponent();
    }

    public HealthViewModel ViewModel { get; }
    public Dictionary<string, string> T { get; }

    private async void OnLoaded(object sender, RoutedEventArgs e) { if (loaded) return; loaded = true; await ViewModel.RefreshAsync(); }
    private async void OnRefresh(object sender, RoutedEventArgs e) => await ViewModel.RefreshAsync();

    private async void OnReport(object sender, RoutedEventArgs e)
    {
        var (html, json) = report();
        Directory.CreateDirectory(reportsFolder);
        var name = $"laudo-{DateTime.Now:yyyy-MM-dd_HHmmss}";
        var htmlPath = Path.Combine(reportsFolder, name + ".html");
        await File.WriteAllTextAsync(htmlPath, html);
        await File.WriteAllTextAsync(Path.Combine(reportsFolder, name + ".json"), json);
        ReportStatus.Text = string.Format(T["Health_Report_Saved"], reportsFolder);
        if (Environment.GetEnvironmentVariable("LOTUSSOUND_FAKE_AUDIO") is not { Length: > 0 })
            await Windows.System.Launcher.LaunchUriAsync(new Uri(htmlPath));
    }

    private void OnChannelsStart(object sender, RoutedEventArgs e) => ViewModel.StartChannels();
    private void OnChannelsAgain(object sender, RoutedEventArgs e) => ViewModel.PlayChannel();
    private void OnSide(object sender, RoutedEventArgs e) => ViewModel.AnswerChannel(Enum.Parse<Side>((string)((FrameworkElement)sender).Tag));

    private void OnAbxStart(object sender, RoutedEventArgs e)
    {
        var p = currentPreset();
        ViewModel.StartAbx(p.Bands, p.Name);
    }

    private void OnPlayA(object sender, RoutedEventArgs e) => ViewModel.PlayA();
    private void OnPlayB(object sender, RoutedEventArgs e) => ViewModel.PlayB();
    private void OnPlayX(object sender, RoutedEventArgs e) => ViewModel.PlayX();
    private void OnAbxAnswer(object sender, RoutedEventArgs e) => ViewModel.AnswerAbx((string)((FrameworkElement)sender).Tag == "A");
}
