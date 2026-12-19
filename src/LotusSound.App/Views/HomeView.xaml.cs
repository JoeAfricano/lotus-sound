using LotusSound.Core.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace LotusSound.App.Views;

/// <summary>Início (M1). Audio events are listened to only while this view is on screen.</summary>
public sealed partial class HomeView : UserControl
{
    private readonly Func<Task<string?>> toggle;

    public HomeView(HomeViewModel viewModel, RetaskViewModel retask, Func<Task<string?>> toggle, UIElement connections)
    {
        ViewModel = viewModel;
        Retask = retask;
        this.toggle = toggle;
        InitializeComponent();
        ConnectionsHost.Content = connections;
    }

    public HomeViewModel ViewModel { get; }
    public RetaskViewModel Retask { get; }

    /// <summary>One click: the same switch as the tray and Ctrl+Alt+F12, checked by the jacks.</summary>
    private async void OnToggle(object sender, RoutedEventArgs e)
    {
        ToggleProblem.Text = "";
        var problem = await toggle();
        ToggleProblem.Text = problem ?? "";
        ToggleProblem.Visibility = problem is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnLoaded(object sender, RoutedEventArgs e) { ViewModel.Activate(); _ = Retask.RefreshAsync(); }

    // Unloaded also fires when the view is re-parented; only stop when it really left the tree.
    private void OnUnloaded(object sender, RoutedEventArgs e) { if (!IsLoaded) ViewModel.Deactivate(); }

    private void OnPanelSideChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args) =>
        ViewModel.ShowFront = sender.SelectedItem == FrontItem;
}
