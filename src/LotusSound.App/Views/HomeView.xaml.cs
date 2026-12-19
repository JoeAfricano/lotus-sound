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
        // Mission: the three steps, each lit when really done (declared in Conexões, switch learned). It leaves when all are done.
        bool[] done = [connections.DeclaredColor(DeviceRole.Speakers) is not null, connections.DeclaredColor(DeviceRole.Headphones) is not null, ready];
        var count = done.Count(d => d);
        SetupCard.Visibility = ready ? Visibility.Collapsed : Visibility.Visible;
        SummaryCard.Visibility = ready ? Visibility.Visible : Visibility.Collapsed;
        MissionProgress.Value = count;
        MissionCount.Text = string.Format(ViewModel["Mission_Count"], count);
        MissionGo.Text = ViewModel[count == 0 ? "Mission_Start" : "Mission_Next"];
        MissionSteps.Children.Clear();
        var current = Array.IndexOf(done, false);
        for (var i = 0; i < done.Length; i++) MissionSteps.Children.Add(Step(i + 1, ViewModel[$"Mission_Step{i + 1}"], done[i], i == current));

        SpeakersChip.Text = connections.Summary(DeviceRole.Speakers);
        PhonesChip.Text = connections.Summary(DeviceRole.Headphones);
        ReadyChip.Text = ready ? ViewModel.ReadyText : ViewModel.NotReadyText;
        ReadyIcon.Glyph = ready ? "\uE73E" : "\uE7BA";

        // Switch sides: the one playing now is lit in the rose gradient.
        SpeakersSideText.Text = ViewModel["Role_Speakers"];
        PhonesSideText.Text = ViewModel["Role_Headphones"];
        Paint(SpeakersSide, Retask.Now == LotusSound.Core.Realtek.OutputTarget.Speakers);
        Paint(PhonesSide, Retask.Now == LotusSound.Core.Realtek.OutputTarget.Headphones);
    }

    private static void Paint(Button side, bool lit)
    {
        side.Style = lit ? (Style)Application.Current.Resources["AccentButtonStyle"] : null;
        if (!lit) { side.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent); side.BorderThickness = new Thickness(0); }
        else { side.ClearValue(BackgroundProperty); side.ClearValue(BorderThicknessProperty); }
        side.Opacity = lit ? 1 : 0.75;
    }

    /// <summary>One mission step: number badge (or ✓ when done), text; the current step is highlighted.</summary>
    private static UIElement Step(int number, string text, bool done, bool current)
    {
        var res = Application.Current.Resources;
        var badge = new Border
        {
            Width = 28, Height = 28, CornerRadius = new CornerRadius(14),
            Background = done ? (Microsoft.UI.Xaml.Media.Brush)res["AccentGradientBrush"] : (Microsoft.UI.Xaml.Media.Brush)res["PillBrush"],
            BorderBrush = current ? (Microsoft.UI.Xaml.Media.Brush)res["RoseBrush"] : null,
            BorderThickness = new Thickness(current ? 1.5 : 0),
            Child = done
                ? new FontIcon { Glyph = "\uE73E", FontSize = 13, Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.White) }
                : new TextBlock { Text = number.ToString(), FontSize = 13, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center, Foreground = (Microsoft.UI.Xaml.Media.Brush)res[current ? "RoseBrush" : "SecondaryTextBrush"] },
        };
        var label = new TextBlock
        {
            Text = text, FontSize = 14, VerticalAlignment = VerticalAlignment.Center,
            FontWeight = current ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
            Foreground = (Microsoft.UI.Xaml.Media.Brush)res[done || current ? "TextBrush" : "SecondaryTextBrush"],
            TextDecorations = done ? Windows.UI.Text.TextDecorations.Strikethrough : Windows.UI.Text.TextDecorations.None,
            Opacity = done ? 0.7 : 1,
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { badge, label } };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(label, $"{number}. {text}{(done ? " ✓" : "")}");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(label, $"MissionStep{number}");
        return row;
    }

    private async void OnSpeakersSide(object sender, RoutedEventArgs e) { if (Retask.Now != LotusSound.Core.Realtek.OutputTarget.Speakers) await SwitchAsync(); }
    private async void OnPhonesSide(object sender, RoutedEventArgs e) { if (Retask.Now != LotusSound.Core.Realtek.OutputTarget.Headphones) await SwitchAsync(); }

    /// <summary>One tap: the same switch as the tray and Ctrl+Alt+F12, checked by the jacks.</summary>
    private async Task SwitchAsync()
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
