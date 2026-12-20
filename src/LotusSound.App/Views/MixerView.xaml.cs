using LotusSound.Core.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace LotusSound.App.Views;

/// <summary>Som (M6 Mixer). The list refreshes every 2 s and the meters 10 times a second, only while this page is on screen.</summary>
public sealed partial class MixerView : UserControl
{
    private readonly DispatcherTimer list = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer meters = new() { Interval = TimeSpan.FromMilliseconds(100) };

    public MixerView(MixerViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        Root.DataContext = viewModel;
        list.Tick += async (_, _) => await ViewModel.RefreshAsync();
        meters.Tick += async (_, _) => await ViewModel.UpdatePeaksAsync();
    }

    public MixerViewModel ViewModel { get; }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        await ViewModel.RefreshAsync();
        list.Start();
        meters.Start();
    }

    // Unloaded also fires when the view is re-parented; stop only when it really left the screen.
    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (IsLoaded) return;
        list.Stop();
        meters.Stop();
    }

    private async void OnResetMix(object sender, RoutedEventArgs e) => await ViewModel.ResetMixAsync();
}
