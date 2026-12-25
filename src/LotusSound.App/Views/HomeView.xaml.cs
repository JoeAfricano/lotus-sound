using LotusSound.Core.Connections;
using LotusSound.Core.QuickSwitch;
using LotusSound.Core.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace LotusSound.App.Views;

/// <summary>
/// Two pages from the same pieces (ADR-009):
/// Início = summary (current output, where the sound can go in one tap, the first-time mission or the summary);
/// Conexões = details (outputs list, the case with its jacks, the full Conexões assistant below).
/// Audio events are listened to only while the view is on screen.
/// </summary>
public sealed partial class HomeView : UserControl
{
    private readonly Func<Task<IReadOnlyList<SwitchTarget>>>? targets;
    private readonly Func<SwitchTarget, Task<string?>>? switchTo;
    private readonly ConnectionsViewModel? connections;
    private readonly Action? openConnections;
    private bool switching;

    /// <summary>Início: the summary. Works for every PC: USB, Bluetooth, front panel, any driver; the Realtek switch adds Caixa and Fone.</summary>
    public HomeView(HomeViewModel viewModel, RetaskViewModel retask, ConnectionsViewModel connections,
        Func<Task<IReadOnlyList<SwitchTarget>>> targets, Func<SwitchTarget, Task<string?>> switchTo, Action openConnections)
        : this(viewModel, retask, viewModel.Heading, viewModel.Tagline)
    {
        this.targets = targets;
        this.switchTo = switchTo;
        this.connections = connections;
        this.openConnections = openConnections;
        OutputsCard.Visibility = Visibility.Collapsed;
        CabinetCard.Visibility = Visibility.Collapsed;
        CabinetColumn.Width = new GridLength(0);
        MainGrid.ColumnSpacing = 0;
        OutputPickerLabel.Text = ViewModel["Home_PlayOn"];
        MissionSkip.Content = ViewModel["Mission_Skip"];
        retask.PropertyChanged += (_, _) => DispatcherQueue.TryEnqueue(() => { UpdateSummary(); _ = RefreshPickerAsync(); }); // may come from a worker thread
        connections.PropertyChanged += (_, _) => UpdateSummary();
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(HomeViewModel.CurrentOutputName)) _ = RefreshPickerAsync();
            else if (e.PropertyName == nameof(HomeViewModel.MissionSkipped)) UpdateSummary(); // skipped from any page that shows the mission
        };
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
        var learned = Retask.IsLearned;
        // Step 3 is only needed when speakers and headphones share one Windows device (rear panel, Case B). With separate
        // devices (front panel, USB, Bluetooth) Windows already switches them, so the step is done by itself.
        var switchReady = learned || connections.Case == ConnectionCase.SeparateDevices;
        bool[] done = [connections.DeclaredColor(DeviceRole.Speakers) is not null, connections.DeclaredColor(DeviceRole.Headphones) is not null, switchReady];
        var count = done.Count(d => d);
        var missionOver = count == done.Length || ViewModel.MissionSkipped;
        SetupCard.Visibility = missionOver ? Visibility.Collapsed : Visibility.Visible;
        SummaryCard.Visibility = missionOver ? Visibility.Visible : Visibility.Collapsed;
        SwitchSoon.Visibility = missionOver ? Visibility.Collapsed : Visibility.Visible;
        SwitchSoonText.Text = ViewModel["Home_SwitchSoon"];
        MissionProgress.Value = count;
        MissionCount.Text = string.Format(ViewModel["Mission_Count"], count);
        MissionGo.Text = ViewModel[count == 0 ? "Mission_Start" : "Mission_Next"];
        MissionSteps.Children.Clear();
        var current = Array.IndexOf(done, false);
        for (var i = 0; i < done.Length; i++) MissionSteps.Children.Add(Step(i + 1, ViewModel[$"Mission_Step{i + 1}"], done[i], i == current));

        SpeakersChip.Text = connections.Summary(DeviceRole.Speakers);
        PhonesChip.Text = connections.Summary(DeviceRole.Headphones);
        ReadyChip.Text = switchReady ? ViewModel.ReadyText : ViewModel.NotReadyText;
        ReadyIcon.Glyph = switchReady ? "\uE73E" : "\uE7BA";
        // Skipped with nothing in the jacks (USB or Bluetooth headset): the jack chips would only say "not marked".
        Chips.Visibility = ViewModel.MissionSkipped && !done[0] && !done[1] ? Visibility.Collapsed : Visibility.Visible;
    }

    /// <summary>
    /// Where the sound can go, one row each: learned Caixa and Fone first, then every other active output (USB, Bluetooth,
    /// HDMI, front panel). Shown from two places on; the one playing now is lit.
    /// </summary>
    private async Task RefreshPickerAsync()
    {
        if (targets is null || switching) return;
        IReadOnlyList<SwitchTarget> list;
        try { list = await targets(); }
        catch (Exception) { OutputPicker.Visibility = Visibility.Collapsed; return; }
        OutputRows.Children.Clear();
        foreach (var target in list.Take(6)) OutputRows.Children.Add(Row(target));
        OutputPicker.Visibility = list.Count >= 2 ? Visibility.Visible : Visibility.Collapsed;
    }

    private Button Row(SwitchTarget target)
    {
        var res = Application.Current.Resources;
        var (glyph, title, detail) = target.Realtek switch
        {
            LotusSound.Core.Realtek.OutputTarget.Speakers => ("\uE7F5", ViewModel["Role_Speakers"], target.Name),
            LotusSound.Core.Realtek.OutputTarget.Headphones => ("\uE7F6", ViewModel["Role_Headphones"], target.Name),
            _ => ("\uE7F5", target.Name, ""),
        };
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = title, FontSize = 14, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        if (detail.Length > 0) text.Children.Add(new TextBlock { Text = detail, FontSize = 12, Opacity = 0.75, TextTrimming = TextTrimming.CharacterEllipsis });
        var grid = new Grid { ColumnSpacing = 12 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(new FontIcon { Glyph = glyph, FontSize = 18, VerticalAlignment = VerticalAlignment.Center });
        Grid.SetColumn(text, 1); grid.Children.Add(text);
        if (target.IsCurrent)
        {
            var check = new FontIcon { Glyph = "\uE73E", FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(check, 2); grid.Children.Add(check);
        }
        var button = new Button
        {
            Content = grid, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(14, 10, 14, 10), Tag = target,
        };
        if (target.IsCurrent) button.Style = (Style)res["AccentButtonStyle"];
        else { button.Background = (Brush)res["SlotBrush"]; button.BorderBrush = (Brush)res["CardBorderBrush"]; }
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(button, "PlayOn_" + target.Key.Replace(':', '_'));
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, detail.Length > 0 ? $"{title} ({detail})" : title);
        button.Click += async (_, _) => { if (!target.IsCurrent) await SwitchAsync(target); };
        return button;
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

    /// <summary>One tap: the same switch as the tray and the hotkey, checked by reading Windows back (and the jacks for Caixa/Fone).</summary>
    private async Task SwitchAsync(SwitchTarget target)
    {
        if (switchTo is null || switching) return;
        switching = true;
        foreach (var b in OutputRows.Children.OfType<Button>()) b.IsEnabled = false;
        ToggleProblem.Text = "";
        string? problem;
        try { problem = await switchTo(target); }
        finally { switching = false; }
        ToggleProblem.Text = problem ?? "";
        ToggleProblem.Visibility = problem is null ? Visibility.Collapsed : Visibility.Visible;
        await RefreshPickerAsync();
    }

    private void OnSkipMission(object sender, RoutedEventArgs e) => ViewModel.MissionSkipped = true;

    private void OnOpenConnections(object sender, RoutedEventArgs e) => openConnections?.Invoke();

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ViewModel.Activate();
        _ = Retask.RefreshAsync();
        if (connections is not null) _ = connections.RefreshAsync(); // the summary reads what was declared in Conexões
        _ = RefreshPickerAsync();
    }

    // Unloaded also fires when the view is re-parented; only stop when it really left the tree.
    private void OnUnloaded(object sender, RoutedEventArgs e) { if (!IsLoaded) ViewModel.Deactivate(); }

    private void OnPanelSideChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args) =>
        ViewModel.ShowFront = sender.SelectedItem == FrontItem;
}
