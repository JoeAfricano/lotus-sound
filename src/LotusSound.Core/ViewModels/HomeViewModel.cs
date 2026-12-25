using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using LotusSound.Core.Abstractions;
using LotusSound.Core.Audio;
using LotusSound.Core.Localization;

namespace LotusSound.Core.ViewModels;

public sealed record JackViewModel(string ColorHex, string ColorName, string PlugText, bool IsPlugged, bool IsUnknown, string EndpointName, string Tooltip, string AutomationId);

public sealed record OutputViewModel(string Name, string Detail, string StateText, bool IsDefault);

/// <summary>
/// Início, "painel ao vivo" (M1). Reads only. Listens to Windows audio events only between Activate (screen shown) and
/// Deactivate (screen hidden), so nothing runs while the page is not visible.
/// </summary>
public sealed class HomeViewModel(IAudioEndpointReader reader, IAudioChangeSource changes, IUiDispatcher ui, ITextCatalog text, IAppLog log, TimeProvider clock,
    ISettingsStore? store = null) : ObservableObject
{
    public const string MissionSkippedKey = "home.mission.skipped";

    /// <summary>The player said the mission is not for them (USB or Bluetooth headset, nothing in the jacks): Início stops asking.</summary>
    public bool MissionSkipped
    {
        get => store?.Get(MissionSkippedKey) == "1";
        set { store?.Set(MissionSkippedKey, value ? "1" : "0"); OnPropertyChanged(); }
    }

    private readonly SemaphoreSlim refreshGate = new(1, 1);
    private CancellationTokenSource? active;
    private string currentOutputName = "";
    private string currentOutputDetail = "";
    private string statusText = "";
    private string? problemText;
    private string? panelNote;
    private bool showFront;
    private bool loaded;

    public ObservableCollection<JackViewModel> RearJacks { get; } = [];
    public ObservableCollection<JackViewModel> FrontJacks { get; } = [];
    public ObservableCollection<OutputViewModel> Outputs { get; } = [];

    public string Heading => text["Home_Heading"];
    public string Tagline => text["Home_Tagline"];
    public string CurrentOutputLabel => text["Home_CurrentOutput"];
    public string OutputsLabel => text["Home_Outputs"];
    public string RearLabel => text["Panel_Rear"];
    public string FrontLabel => text["Panel_Front"];
    public string SwitchSoon => text["Home_SwitchSoon"];
    public string PanelLegend => text["Panel_Legend"];
    /// <summary>Any screen text by key (mission steps and switch sides are built in the view).</summary>
    public string this[string key] => text[key];
    public string SetupTitle => text["Setup_Title"];
    public string SetupText => text["Setup_Text"];
    public string SetupButton => text["Setup_Button"];
    public string HotkeyHint => text["Summary_Hotkey"];
    public string EditConnections => text["Summary_Edit"];
    public string ReadyText => text["Summary_Ready"];
    public string NotReadyText => text["Summary_NotReady"];
    public string ConnectionsHeading => text["Section_connections_Title"];
    public string ConnectionsTagline => text["Section_connections_Subtitle"];

    public string CurrentOutputName { get => currentOutputName; private set => SetProperty(ref currentOutputName, value); }
    public string CurrentOutputDetail { get => currentOutputDetail; private set => SetProperty(ref currentOutputDetail, value); }
    public string StatusText { get => statusText; private set => SetProperty(ref statusText, value); }
    public string? ProblemText { get => problemText; private set { if (SetProperty(ref problemText, value)) OnPropertyChanged(nameof(HasProblem)); } }
    public bool HasProblem => problemText is not null;
    public string? PanelNote { get => panelNote; private set { if (SetProperty(ref panelNote, value)) OnPropertyChanged(nameof(HasPanelNote)); } }
    public bool HasPanelNote => panelNote is not null;
    public bool HasFront => FrontJacks.Count > 0;
    public bool Loaded { get => loaded; private set => SetProperty(ref loaded, value); }

    /// <summary>Rear by default; the front panel is optional (the owner of the project does not use it).</summary>
    public bool ShowFront
    {
        get => showFront;
        set { if (SetProperty(ref showFront, value)) { OnPropertyChanged(nameof(ShowRear)); OnPropertyChanged(nameof(VisibleJacks)); } }
    }
    public bool ShowRear => !showFront;
    public ObservableCollection<JackViewModel> VisibleJacks => showFront ? FrontJacks : RearJacks;

    // Início and Conexões both show this view model: count them, so leaving one page does not stop the other.
    private int users;

    public void Activate()
    {
        users++;
        if (active is not null) return;
        active = new CancellationTokenSource();
        changes.Changed += OnChanged;
        changes.Start();
        _ = RefreshAsync();
    }

    public void Deactivate()
    {
        if (users > 0 && --users > 0) return;
        if (active is null) return;
        changes.Changed -= OnChanged;
        changes.Stop();
        active.Cancel(); active.Dispose(); active = null;
    }

    private void OnChanged(object? sender, EventArgs e) => _ = RefreshAsync();

    public async Task RefreshAsync()
    {
        var token = active?.Token ?? CancellationToken.None;
        await refreshGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            AudioSnapshot snapshot;
            try { snapshot = AudioInterpreter.Interpret(await reader.ReadAsync(token).ConfigureAwait(false), clock.GetLocalNow()); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                log.Warning("Reading audio devices failed", ex);
                ui.Post(() => { ProblemText = text["Home_ReadFailed"]; StatusText = text["State_NotVerified"]; Loaded = true; });
                return;
            }
            foreach (var anomaly in snapshot.Anomalies) log.Warning("Impossible audio reading ignored: " + anomaly);
            ui.Post(() => Apply(snapshot));
        }
        finally { refreshGate.Release(); }
    }

    private void Apply(AudioSnapshot snapshot)
    {
        ProblemText = null;
        var current = snapshot.Default;
        CurrentOutputName = current?.Name ?? text["Home_NoOutput"];
        CurrentOutputDetail = current?.AdapterName ?? "";

        // The physical panel: analog jacks on the case (rear or front), from every endpoint of the same adapters.
        Replace(RearJacks, Jacks(snapshot, JackLocation.Rear));
        Replace(FrontJacks, Jacks(snapshot, JackLocation.Front));
        OnPropertyChanged(nameof(HasFront));
        if (!HasFront && ShowFront) ShowFront = false;
        OnPropertyChanged(nameof(VisibleJacks));
        PanelNote = RearJacks.Count == 0 && FrontJacks.Count == 0 ? text["Panel_NoJacks"] : null;

        // Outputs worth showing: working or unplugged ones; HDMI/digital outputs that are not present stay out of the way.
        Replace(Outputs, snapshot.Endpoints
            .Where(e => e.State == EndpointState.Active || e.IsDefault || (e.State == EndpointState.Unplugged && e.Jacks.Any(j => j.Location is JackLocation.Rear or JackLocation.Front)))
            .OrderByDescending(e => e.IsDefault).ThenBy(e => e.State).ThenBy(e => e.Name)
            .Select(e => new OutputViewModel(e.Name, e.AdapterName ?? "", text[$"Endpoint_{e.State}"], e.IsDefault)));
        StatusText = text.Format("Home_UpdatedAt", snapshot.TakenAt.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture));
        Loaded = true;
    }

    private IEnumerable<JackViewModel> Jacks(AudioSnapshot snapshot, JackLocation where) =>
        snapshot.Endpoints.SelectMany(e => e.Jacks.Select((j, i) => (Endpoint: e, Jack: j, Index: i)))
            .Where(x => x.Jack.Location == where && x.Jack.Connector is not (JackConnector.OtherDigital or JackConnector.Internal))
            .Select(x =>
            {
                var color = text[JackColors.TextKey(x.Jack.ColorHex, x.Jack.HasColor)];
                var plug = text[$"Plug_{x.Jack.Plug}"];
                return new JackViewModel(x.Jack.ColorHex, color, plug, x.Jack.Plug == PlugState.Plugged, x.Jack.Plug == PlugState.Unknown,
                    x.Endpoint.Name, text.Format("Jack_Tooltip", color, plug, x.Endpoint.Name),
                    $"Jack_{where}_{color}_{x.Index}".Replace(' ', '_'));
            });

    private static void Replace<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        var list = items.ToList();
        if (target.SequenceEqual(list)) return;
        target.Clear();
        foreach (var item in list) target.Add(item);
    }
}
