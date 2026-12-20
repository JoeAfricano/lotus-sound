using LotusSound.Core.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace LotusSound.App.Views;

/// <summary>The Automação card inside Configurações (ADR-008: no tab of its own).</summary>
public sealed partial class AutomationView : UserControl
{
    public AutomationView(AutomationViewModel viewModel)
    {
        ViewModel = viewModel;
        T = LotusSound.Core.Localization.TextCatalog.Resources.GetResourceSet(System.Globalization.CultureInfo.InvariantCulture, true, true)!
            .Cast<System.Collections.DictionaryEntry>().Select(d => (string)d.Key).Where(k => k.StartsWith("Auto_", StringComparison.Ordinal))
            .ToDictionary(k => k, k => viewModel.Text[k]);
        InitializeComponent();
        viewModel.Runs.CollectionChanged += (_, _) => ShowRunsEmpty();
        Loaded += (_, _) => { viewModel.Apply(); ShowRunsEmpty(); };
    }

    public AutomationViewModel ViewModel { get; }
    public Dictionary<string, string> T { get; }

    private void ShowRunsEmpty() => RunsEmpty.Visibility = ViewModel.Runs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    private async void OnProfile(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is string id) await ViewModel.ActivateProfileAsync(id);
    }

    private void OnResume(object sender, RoutedEventArgs e) { if ((sender as FrameworkElement)?.Tag is RuleRowViewModel r) ViewModel.Resume(r); }
    private void OnRemove(object sender, RoutedEventArgs e) { if ((sender as FrameworkElement)?.Tag is RuleRowViewModel r) ViewModel.Remove(r); }

    private void OnAdd(object sender, RoutedEventArgs e)
    {
        ViewModel.AddRule();
        EditorStatus.Text = ViewModel.EditorStatus;
    }
}
