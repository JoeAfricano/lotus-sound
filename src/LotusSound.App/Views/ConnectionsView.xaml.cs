using LotusSound.Core.Connections;
using LotusSound.Core.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace LotusSound.App.Views;

/// <summary>Conexões (M2). Drag and drop only carries the role name; the ViewModel decides what it means.</summary>
public sealed partial class ConnectionsView : UserControl
{
    /// <param name="embedded">Shown inside Início: no own scrolling or page margin, and a section title instead of a page title.</param>
    public ConnectionsView(ConnectionsViewModel viewModel, RetaskViewModel retask, bool embedded = false)
    {
        ViewModel = viewModel;
        Retask = retask;
        // Changed comes from a worker thread after a switch: the view model must be touched on the UI thread.
        retask.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(RetaskViewModel.IsLearned)) viewModel.SetSwitchReady(retask.IsLearned); };
        retask.Changed += (_, _) => DispatcherQueue.TryEnqueue(() => { viewModel.SetSwitchReady(retask.IsLearned); _ = viewModel.RefreshAsync(); });
        InitializeComponent();
        Root.DataContext = viewModel;
        if (embedded)
        {
            Root.VerticalScrollMode = ScrollMode.Disabled;
            Root.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            Body.Margin = new Thickness(0);
            if (Header.Children[0] is TextBlock title)
            {
                title.FontSize = 24;
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(title, "ConnectionsTitle");
            }
        }
    }

    public ConnectionsViewModel ViewModel { get; }
    public RetaskViewModel Retask { get; }

    private void OnLoaded(object sender, RoutedEventArgs e) { ViewModel.Activate(); _ = Retask.RefreshAsync(); }

    private async void OnAutoLearn(object sender, RoutedEventArgs e) =>
        await Retask.AutoLearnAsync(ViewModel.DeclaredColor(DeviceRole.Speakers), ViewModel.DeclaredColor(DeviceRole.Headphones));
    private async void OnTeachStart(object sender, RoutedEventArgs e) => await Retask.StartTeachingAsync();
    private async void OnTeachFinish(object sender, RoutedEventArgs e) => await Retask.FinishTeachingAsync();
    private void OnOpenConsole(object sender, RoutedEventArgs e) => Retask.OpenConsole();
    private void OnForget(object sender, RoutedEventArgs e) => Retask.Forget();
    private void OnUseSpeakers(object sender, RoutedEventArgs e) => _ = ConfirmAndUse(LotusSound.Core.Realtek.OutputTarget.Speakers);
    private void OnUseHeadphones(object sender, RoutedEventArgs e) => _ = ConfirmAndUse(LotusSound.Core.Realtek.OutputTarget.Headphones);

    /// <summary>Nothing changes in Windows without this confirmation (master prompt 7.2).</summary>
    private async Task ConfirmAndUse(LotusSound.Core.Realtek.OutputTarget target)
    {
        try
        {
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot, Title = Retask.ConfirmTitle,
                Content = new TextBlock { Text = Retask.ConfirmText, TextWrapping = TextWrapping.WrapWholeWords, MaxWidth = 420 },
                PrimaryButtonText = Retask.ConfirmLabel, CloseButtonText = Retask.CancelLabel, DefaultButton = ContentDialogButton.Close,
                RequestedTheme = ElementTheme.Dark,
            };
            if (await dialog.ShowAsync() == ContentDialogResult.Primary) await Retask.UseAsync(target);
        }
        catch (Exception ex) { Infrastructure.Logging.LogSetup.Error(ex, "Switch confirmation failed"); }
    }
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
