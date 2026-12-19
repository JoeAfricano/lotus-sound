using LotusSound.Core.Connections;
using LotusSound.Core.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace LotusSound.App.Views;

/// <summary>
/// Two pages from the same pieces (ADR-009):
/// Início = summary (current output, the one-click switch, where the speakers and headphones are, first-time setup card);
/// Conexões = details (outputs list, the case with its jacks, the full Conexões assistant below).
/// Audio events are listened to only while the view is on screen.
/// </summary>
public sealed partial class HomeView : UserControl
{
    private readonly Func<Task<string?>>? toggle;
    private readonly ConnectionsViewModel? connections;
    private readonly Action? openConnections;

    /// <summary>Início: the summary.</summary>
    public HomeView(HomeViewModel viewModel, RetaskViewModel retask, ConnectionsViewModel connections, Func<Task<string?>> toggle, Action openConnections)
        : this(viewModel, retask, viewModel.Heading, viewModel.Tagline)
    {
        this.toggle = toggle;
        this.connections = connections;
        this.openConnections = openConnections;
        OutputsCard.Visibility = Visibility.Collapsed;
        CabinetCard.Visibility = Visibility.Collapsed;
        CabinetColumn.Width = new GridLength(0);
        retask.PropertyChanged += (_, _) => DispatcherQueue.TryEnqueue(UpdateSummary); // may come from a worker thread after a switch
        connections.PropertyChanged += (_, _) => UpdateSummary();
        UpdateSummary();
    }

    /// <summary>Conexões: the details, with the assistant below.</summary>
    public HomeView(HomeViewModel viewModel, RetaskViewModel retask, UIElement assistant) : this(viewModel, retask, viewModel.ConnectionsHeading, viewModel.ConnectionsTagline)
    {
        HeroCard.Visibility = Visibility.Collapsed;
        ConnectionsHost.Content = assistant;
    }

    private HomeView(HomeViewModel viewModel, RetaskViewModel retask, string heading, string tagline)
    {
        ViewModel = viewModel;
        PageHeading = heading;
        PageTagline = tagline;
        Retask = retask;
        InitializeComponent();
    }

    public HomeViewModel ViewModel { get; }
    public RetaskViewModel Retask { get; }
    public string PageHeading { get; }
    public string PageTagline { get; }

    private void UpdateSummary()
    {
        if (connections is null) return;
        var ready = Retask.IsLearned;
        var declared = connections.DeclaredColor(DeviceRole.Speakers) is not null && connections.DeclaredColor(DeviceRole.Headphones) is not null;
        // Set up = both declared and the switch learned. Until then, one card with one button to Conexões.
        SummaryCard.Visibility = ready || declared ? Visibility.Visible : Visibility.Collapsed;
        SetupCard.Visibility = ready ? Visibility.Collapsed : Visibility.Visible;
        SpeakersChip.Text = connections.Summary(DeviceRole.Speakers);
        PhonesChip.Text = connections.Summary(DeviceRole.Headphones);
        ReadyChip.Text = ready ? ViewModel.ReadyText : ViewModel.NotReadyText;
        ReadyIcon.Glyph = ready ? "\uE73E" : "\uE7BA";
    }

    /// <summary>One click: the same switch as the tray and Ctrl+Alt+F12, checked by the jacks.</summary>
    private async void OnToggle(object sender, RoutedEventArgs e)
    {
        if (toggle is null) return;
        ToggleProblem.Text = "";
        var problem = await toggle();
        ToggleProblem.Text = problem ?? "";
        ToggleProblem.Visibility = problem is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private void OnOpenConnections(object sender, RoutedEventArgs e) => openConnections?.Invoke();

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ViewModel.Activate();
        _ = Retask.RefreshAsync();
        if (connections is not null) _ = connections.RefreshAsync(); // the summary reads what was declared in Conexões
    }

    // Unloaded also fires when the view is re-parented; only stop when it really left the tree.
    private void OnUnloaded(object sender, RoutedEventArgs e) { if (!IsLoaded) ViewModel.Deactivate(); }

    private void OnPanelSideChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args) =>
        ViewModel.ShowFront = sender.SelectedItem == FrontItem;
}
