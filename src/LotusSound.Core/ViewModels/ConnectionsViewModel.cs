using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using LotusSound.Core.Abstractions;
using LotusSound.Core.Audio;
using LotusSound.Core.Connections;
using LotusSound.Core.Domain;
using LotusSound.Core.Localization;

namespace LotusSound.Core.ViewModels;

public sealed record RoleTile(DeviceRole Role, string Title, string Subtitle, string Glyph, string AutomationId);

/// <summary>One jack of the panel in the assistant. RoleIndex: 0 = not told yet, 1..4 = Caixa, Fone, Headset, Nada.</summary>
public sealed class JackSlotViewModel(ConnectionsViewModel owner, PhysicalJack jack, string colorName, string sideText) : ObservableObject
{
    private int roleIndex;
    private string plugText = "", checkText = "", checkState = "NotVerified";
    private bool quiet;

    public string Key { get; } = jack.Key;
    /// <summary>Pink is the microphone jack. Microphones come in a later version, so it shows in gray and cannot be chosen yet.</summary>
    public bool IsMicOnly { get; } = JackColors.TextKey(jack.ColorHex, jack.HasColor) == "Color_Pink";
    public bool IsEditable => !IsMicOnly;
    public double SlotOpacity => IsMicOnly ? 0.55 : 1;
    public string ColorHex => IsMicOnly ? "#808080" : jack.ColorHex;
    public string ColorName { get; } = colorName;
    public string SideText { get; } = sideText;
    public bool IsPlugged => jack.Plug == PlugState.Plugged;
    public bool IsUnknown => jack.Plug == PlugState.Unknown;
    public string AutomationId { get; } = $"Slot_{jack.Location}_{jack.ColorHex.TrimStart('#')}_{jack.Key[(jack.Key.LastIndexOfAny(['|', ':']) + 1)..]}";
    public string PlugText { get => plugText; set => SetProperty(ref plugText, value); }
    public string CheckText { get => checkText; set => SetProperty(ref checkText, value); }
    /// <summary>Ok / Warning / Failure / NotVerified (the view maps it to the state color).</summary>
    public string CheckState { get => checkState; set => SetProperty(ref checkState, value); }

    public int RoleIndex
    {
        get => roleIndex;
        set { if (value < 0) return; // a ComboBox without items yet reports -1: never read that as an answer
            if (SetProperty(ref roleIndex, value) && !quiet) owner.Declare(Key, value <= 0 ? null : (DeviceRole)(value - 1)); }
    }

    internal void ShowRole(DeviceRole? role) { quiet = true; RoleIndex = role is { } r ? (int)r + 1 : 0; quiet = false; }
}

/// <summary>Conexões (M2): the user tells what is plugged where; the app classifies Case A/B/C and explains it.</summary>
public sealed class ConnectionsViewModel : ObservableObject
{
    private readonly IAudioEndpointReader reader;
    private readonly IAudioChangeSource changes;
    private readonly IUiDispatcher ui;
    private readonly ITextCatalog text;
    private readonly IAppLog log;
    private readonly IPortDeclarationStore store;
    private readonly SemaphoreSlim gate = new(1, 1);
    private Dictionary<string, DeviceRole> declarations;
    private (string Key, DeviceRole? Previous)? lastChange;
    private IReadOnlyList<PhysicalJack> jacks = [];
    private bool driverReportsJacks = true, active, readFailed, switchReady;
    private string? layout;
    private string caseTitle = "", caseExplanation = "", nextStep = "", caseState = "NotVerified";

    public ConnectionsViewModel(IAudioEndpointReader reader, IAudioChangeSource changes, IUiDispatcher ui, ITextCatalog text, IAppLog log, IPortDeclarationStore store)
    {
        (this.reader, this.changes, this.ui, this.text, this.log, this.store) = (reader, changes, ui, text, log, store);
        declarations = new(store.Load());
        layout = store.LoadLayout();
        Roles = [text["Role_None"], text["Role_Speakers"], text["Role_Headphones"], text["Role_Headset"], text["Role_Nothing"]];
        Tiles =
        [
            new(DeviceRole.Speakers, text["Role_Speakers"], text["Role_Speakers_Hint"], "", "Tile_Speakers"),
            new(DeviceRole.Headphones, text["Role_Headphones"], text["Role_Headphones_Hint"], "", "Tile_Headphones"),
            new(DeviceRole.Headset, text["Role_Headset"], text["Role_Headset_Hint"], "", "Tile_Headset"),
            new(DeviceRole.Nothing, text["Role_Nothing"], text["Role_Nothing_Hint"], "", "Tile_Nothing"),
        ];
        Layouts = PanelLayouts.All.Select(l => text[$"Layout_{l}"]).ToList();
    }

    public ObservableCollection<JackSlotViewModel> Slots { get; } = [];
    public IReadOnlyList<string> Roles { get; }
    public IReadOnlyList<RoleTile> Tiles { get; }
    public IReadOnlyList<string> Layouts { get; }
    public ITextCatalog Text => text;

    public string Heading => text["Section_connections_Title"];
    public string Tagline => text["Section_connections_Subtitle"];
    public string DragHint => text["Connections_DragHint"];
    public string StatusHeading => text["Connections_Status"];
    public string UndoLabel => text["Action_Undo"];
    public string LayoutLabel => text["Connections_Layout"];

    public string CaseTitle { get => caseTitle; private set => SetProperty(ref caseTitle, value); }
    public string CaseExplanation { get => caseExplanation; private set => SetProperty(ref caseExplanation, value); }
    public string NextStep { get => nextStep; private set { if (SetProperty(ref nextStep, value)) OnPropertyChanged(nameof(HasNextStep)); } }
    public bool HasNextStep => nextStep.Length > 0;
    public string CaseState { get => caseState; private set => SetProperty(ref caseState, value); }
    public ConnectionCase Case { get; private set; } = ConnectionCase.Incomplete;
    public bool CanUndo => lastChange is not null;
    public bool ShowLayoutPicker => !driverReportsJacks;

    public int LayoutIndex
    {
        get => layout is null ? 0 : Math.Max(0, PanelLayouts.All.ToList().IndexOf(layout));
        set
        {
            var next = PanelLayouts.All[Math.Clamp(value, 0, PanelLayouts.All.Count - 1)];
            if (next == (layout ?? PanelLayouts.Three)) return;
            layout = next; store.SaveLayout(next);
            OnPropertyChanged();
            if (!driverReportsJacks) Rebuild(PanelLayouts.Slots(next));
        }
    }

    public void Activate()
    {
        if (active) return;
        active = true;
        changes.Changed += OnChanged; changes.Start();
        _ = RefreshAsync();
    }

    public void Deactivate()
    {
        if (!active) return;
        active = false;
        changes.Changed -= OnChanged; changes.Stop();
    }

    private void OnChanged(object? sender, EventArgs e) => _ = RefreshAsync();

    public async Task RefreshAsync()
    {
        await gate.WaitAsync().ConfigureAwait(false);
        try
        {
            IReadOnlyList<PhysicalJack> found;
            try { found = ConnectionClassifier.PhysicalJacks(AudioInterpreter.Interpret(await reader.ReadAsync(CancellationToken.None).ConfigureAwait(false), DateTimeOffset.Now)); }
            catch (Exception ex) { log.Warning("Connections: reading audio failed", ex); ui.Post(() => { readFailed = true; Rebuild([]); }); return; }
            ui.Post(() =>
            {
                readFailed = false;
                driverReportsJacks = found.Count > 0;
                OnPropertyChanged(nameof(ShowLayoutPicker));
                Rebuild(driverReportsJacks ? found : PanelLayouts.Slots(layout ?? PanelLayouts.Three));
            });
        }
        finally { gate.Release(); }
    }

    /// <summary>Saves the user's answer. Only Lotus Sound data changes (nothing in Windows); Desfazer undoes the last one.</summary>
    public void Declare(string key, DeviceRole? role)
    {
        lastChange = (key, declarations.TryGetValue(key, out var previous) ? previous : null);
        Apply(key, role);
        OnPropertyChanged(nameof(CanUndo));
    }

    public void Undo()
    {
        if (lastChange is not { } change) return;
        lastChange = null;
        Apply(change.Key, change.Previous);
        OnPropertyChanged(nameof(CanUndo));
    }

    /// <summary>Color of the rear jack the user said has this role (a headset counts as headphones), or null.</summary>
    public string? DeclaredColor(DeviceRole role) => jacks
        .Where(j => j.Location == JackLocation.Rear && declarations.TryGetValue(j.Key, out var r) && (r == role || (role == DeviceRole.Headphones && r == DeviceRole.Headset)))
        .Select(j => j.ColorHex).FirstOrDefault();

    /// <summary>Início summary: "Caixa no azul" / "Fone no verde", or "falta marcar" when that role is not declared yet.</summary>
    public string Summary(DeviceRole role) => DeclaredColor(role) is { } hex
        ? string.Format(text[role == DeviceRole.Speakers ? "Summary_Speakers" : "Summary_Phones"], text[JackColors.TextKey(hex, true)].ToLowerInvariant())
        : text[role == DeviceRole.Speakers ? "Summary_NoSpeakers" : "Summary_NoPhones"];

    /// <summary>Set by the screen when the learned speaker/headphone switch exists, so the status says it is ready instead of asking to teach.</summary>
    public void SetSwitchReady(bool ready) { if (switchReady == ready) return; switchReady = ready; Rebuild(jacks); }

    private void Apply(string key, DeviceRole? role)
    {
        if (role is { } r) declarations[key] = r; else declarations.Remove(key);
        store.Save(key, role);
        Rebuild(jacks);
    }

    private void Rebuild(IReadOnlyList<PhysicalJack> next)
    {
        jacks = next;
        if (!Slots.Select(s => s.Key).SequenceEqual(next.Select(j => j.Key)))
        {
            Slots.Clear();
            foreach (var j in next)
                Slots.Add(new JackSlotViewModel(this, j, text[JackColors.TextKey(j.ColorHex, j.HasColor)], text[j.Location == JackLocation.Front ? "Panel_Front" : "Panel_Rear"]));
        }
        var plan = ConnectionClassifier.Classify(next, declarations);
        foreach (var slot in Slots)
        {
            var status = plan.Jacks.First(s => s.Key == slot.Key);
            var jack = next.First(j => j.Key == slot.Key);
            slot.ShowRole(status.Role);
            slot.PlugText = jack.IsInputNow ? $"{text["Plug_InputNow"]} · {text[$"Plug_{jack.Plug}"]}" : text[$"Plug_{jack.Plug}"];
            slot.CheckState = status.Check.State.ToString();
            slot.CheckText = status.Role is null ? text["Check_NotDeclared"] : text[$"Check_{status.Check.Reason}"];
            if (slot.IsMicOnly) { slot.PlugText = text["Plug_MicLater"]; slot.CheckState = nameof(Domain.CheckState.NotVerified); slot.CheckText = ""; }
        }
        Case = plan.Case;
        OnPropertyChanged(nameof(Case));
        if (readFailed)
        {
            CaseTitle = text["State_NotVerified"]; CaseExplanation = text["Home_ReadFailed"]; NextStep = ""; CaseState = nameof(Domain.CheckState.NotVerified);
            return;
        }
        var ready = plan.Case == ConnectionCase.SameDevice && plan.IsRealtekSameDevice && switchReady;
        CaseTitle = ready ? text["Case_SameDevice_Ready_Title"] : text[$"Case_{plan.Case}_Title"];
        CaseExplanation = ready ? text["Case_SameDevice_Ready_Text"] : plan.Case == ConnectionCase.SameDevice && !plan.IsRealtekSameDevice ? text["Case_SameDevice_TextOther"] : text[$"Case_{plan.Case}_Text"];
        NextStep = plan.Case switch
        {
            ConnectionCase.SameDevice when ready => "",
            ConnectionCase.SameDevice => text[plan.IsRealtekSameDevice ? "Case_SameDevice_Next_Realtek" : "Case_SameDevice_Next_Other"],
            ConnectionCase.SeparateDevices => text["Case_SeparateDevices_Next"],
            _ => "",
        };
        CaseState = plan.Case switch
        {
            ConnectionCase.SeparateDevices => nameof(Domain.CheckState.Ok),
            ConnectionCase.SameDevice when ready => nameof(Domain.CheckState.Ok),
            ConnectionCase.SameDevice => nameof(Domain.CheckState.Warning),
            _ => nameof(Domain.CheckState.NotVerified),
        };
    }
}
