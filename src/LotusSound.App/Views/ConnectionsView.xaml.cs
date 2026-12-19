using LotusSound.Core.Connections;
using LotusSound.Core.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace LotusSound.App.Views;

/// <summary>Conexões (M2). Drag and drop only carries the role name; the ViewModel decides what it means.</summary>
public sealed partial class ConnectionsView : UserControl
{
    public ConnectionsView(ConnectionsViewModel viewModel)
    {
        ViewModel = viewModel;
        InitializeComponent();
        Root.DataContext = viewModel;
    }

    public ConnectionsViewModel ViewModel { get; }

    private void OnLoaded(object sender, RoutedEventArgs e) => ViewModel.Activate();
    private void OnUnloaded(object sender, RoutedEventArgs e) { if (!IsLoaded) ViewModel.Deactivate(); }
    private void OnUndo(object sender, RoutedEventArgs e) => ViewModel.Undo();

    private void OnTileDragStarting(UIElement sender, DragStartingEventArgs args)
    {
        if (sender is FrameworkElement { DataContext: RoleTile tile }) { args.Data.SetText(tile.Role.ToString()); args.Data.RequestedOperation = DataPackageOperation.Copy; }
    }

    private void OnSlotDragOver(object sender, DragEventArgs e)
    {
        if (e.DataView.Contains(StandardDataFormats.Text)) e.AcceptedOperation = DataPackageOperation.Copy;
    }

    private async void OnSlotDrop(object sender, DragEventArgs e)
    {
        try
        {
            if (sender is not FrameworkElement { DataContext: JackSlotViewModel slot } || !e.DataView.Contains(StandardDataFormats.Text)) return;
            if (Enum.TryParse<DeviceRole>(await e.DataView.GetTextAsync(), out var role)) ViewModel.Declare(slot.Key, role);
        }
        catch (Exception ex) { Infrastructure.Logging.LogSetup.Error(ex, "Drop on a jack failed"); }
    }
}
