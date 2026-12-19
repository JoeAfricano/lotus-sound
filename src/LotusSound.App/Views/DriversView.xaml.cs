using LotusSound.Core.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Serilog;

namespace LotusSound.App.Views;

/// <summary>Drivers (ADR-007): reads the PC once and opens official pages in the browser. Never installs anything.</summary>
public sealed partial class DriversView : UserControl
{
    public DriversView(DriversViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
    }

    public DriversViewModel ViewModel { get; }

    private void OnLoaded(object sender, RoutedEventArgs e) => _ = ViewModel.ActivateAsync();

    private async void OnLinkClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string url } || !Uri.TryCreate(url, UriKind.Absolute, out var uri)) return;
        // Only the fixed official addresses of DriverGuide reach here (https or ms-settings).
        if (uri.Scheme is not ("https" or "ms-settings")) return;
        try { await Windows.System.Launcher.LaunchUriAsync(uri); }
        catch (Exception ex) { Log.Warning(ex, "Opening {Url} failed", url); }
    }
}
