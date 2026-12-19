using LotusSound.Core.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace LotusSound.App.Views;

/// <summary>Início (M1). Audio events are listened to only while this view is on screen.</summary>
public sealed partial class HomeView : UserControl
{
    public HomeView(HomeViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
    }

    public HomeViewModel ViewModel { get; }

    private void OnLoaded(object sender, RoutedEventArgs e) => ViewModel.Activate();

    // Unloaded also fires when the view is re-parented; only stop when it really left the tree.
    private void OnUnloaded(object sender, RoutedEventArgs e) { if (!IsLoaded) ViewModel.Deactivate(); }

    private void OnPanelSideChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args) =>
        ViewModel.ShowFront = sender.SelectedItem == FrontItem;
}
