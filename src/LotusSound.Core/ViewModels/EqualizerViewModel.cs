using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using LotusSound.Core.Abstractions;
using LotusSound.Core.Domain;
using LotusSound.Core.Eq;
using LotusSound.Core.Localization;

namespace LotusSound.Core.ViewModels;

public sealed class EqBandViewModel(EqualizerViewModel owner, EqBand band, int number) : ObservableObject
{
    private EqBand band = band.Clamped();
    public int Number { get; set; } = number;
    public string Title => "#" + Number;
    public string AutomationId => "Band_" + Number;
    public EqBand Band => band;

    public int KindIndex { get => (int)band.Kind; set { if (value >= 0) Change(band with { Kind = (FilterKind)value }); } }
    public double Frequency { get => band.Frequency; set => Change(band with { Frequency = value }); }
    public double Gain { get => band.Gain; set => Change(band with { Gain = value }); }
    public double Q { get => band.Q; set => Change(band with { Q = value }); }
    public bool Enabled { get => band.Enabled; set => Change(band with { Enabled = value }); }
    public bool HasGain => band.HasGain;
    public string FrequencyText => band.Frequency >= 1000 ? (band.Frequency / 1000).ToString("0.##", CultureInfo.CurrentCulture) + " kHz" : band.Frequency.ToString("0", CultureInfo.CurrentCulture) + " Hz";

    public void Change(EqBand next)
    {
        next = next.Clamped();
        if (next == band) return;
        band = next;
        OnPropertyChanged(string.Empty);
        owner.BandChanged();
    }
}

public sealed record EqCheckRow(string Title, string StateText, CheckState State, string Detail)
{
    public string StateKey => State.ToString();
}

/// <summary>Equalizador (M8): presets, up to 10 bands, curve, automatic preamp, AutoEq, A/B, APO watch. Writes only through EqualizerService.</summary>
public sealed class EqualizerViewModel : ObservableObject
{
    public const string PresetsKey = "eq.presets", CurrentKey = "eq.current", DeviceKey = "eq.device", BuildKey = "eq.windowsBuild";
    public const string OfficialSite = "https://sourceforge.net/projects/equalizerapo/";
    private readonly EqualizerService service;
    private readonly IApoHost apo;
    private readonly ISettingsStore store;
    private readonly ITextCatalog text;
    private readonly string windowsBuild;
    private readonly List<EqPreset> userPresets;
    private int presetIndex = -1, deviceIndex = -1;
    private bool autoPreamp = true, busy, loading;
    private double manualPreamp;
    private string status = "", name = "";
    private ApoStatus apoStatus = ApoStatus.Missing;

    public EqualizerViewModel(EqualizerService service, IApoHost apo, ISettingsStore store, ITextCatalog text, string windowsBuild)
    {
        this.service = service; this.apo = apo; this.store = store; this.text = text; this.windowsBuild = windowsBuild;
        userPresets = EqFile.LoadList(store.Get(PresetsKey));
        KindNames = [text["Eq_Kind_Peaking"], text["Eq_Kind_LowShelf"], text["Eq_Kind_HighShelf"], text["Eq_Kind_LowPass"], text["Eq_Kind_HighPass"]];
        LoadTone();
        LoadExtras();
        RebuildPresets();
    }

    // Quick controls (inspired by one-knob enhancers): three gentle tone shelves on top of the preset, ±6 dB, saved apart.
    public const string ToneKey = "eq.tone";
    public const double ToneLimit = 6;
    private double toneBass, toneClarity, toneTreble;

    /// <summary>Graves: low shelf at 105 Hz.</summary>
    public double ToneBass { get => toneBass; set => SetTone(ref toneBass, value); }
    /// <summary>Clareza: presence peak at 3 kHz (voices, footsteps).</summary>
    public double ToneClarity { get => toneClarity; set => SetTone(ref toneClarity, value); }
    /// <summary>Agudos: high shelf at 10 kHz (air, detail).</summary>
    public double ToneTreble { get => toneTreble; set => SetTone(ref toneTreble, value); }
    public string ToneBassText => Db(toneBass);
    public string ToneClarityText => Db(toneClarity);
    public string ToneTrebleText => Db(toneTreble);

    private static string Db(double v) => (v > 0 ? "+" : "") + v.ToString("0.0", CultureInfo.CurrentCulture) + " dB";

    private void SetTone(ref double field, double value)
    {
        value = Math.Clamp(Math.Round(value * 2) / 2, -ToneLimit, ToneLimit);
        if (!SetProperty(ref field, value)) return;
        store.Set(ToneKey, string.Join(";", new[] { toneBass, toneClarity, toneTreble }.Select(v => v.ToString(CultureInfo.InvariantCulture))));
        foreach (var n in new[] { nameof(ToneBassText), nameof(ToneClarityText), nameof(ToneTrebleText), nameof(HasTone) }) OnPropertyChanged(n);
        BandChanged();
        PlayScene();
    }

    public bool HasTone => toneBass != 0 || toneClarity != 0 || toneTreble != 0;

    public void ResetTone() { ToneBass = 0; ToneClarity = 0; ToneTreble = 0; }

    /// <summary>The quick controls as filters; a control at 0 adds nothing.</summary>
    public static IEnumerable<EqBand> ToneBands(double bass, double clarity, double treble)
    {
        if (bass != 0) yield return new(FilterKind.LowShelf, 105, bass, 0.7);
        if (clarity != 0) yield return new(FilterKind.Peaking, 3000, clarity, 0.9);
        if (treble != 0) yield return new(FilterKind.HighShelf, 10000, treble, 0.7);
    }

    // Engine-only controls (Lotus Sound engine): balance, mono and left/right swap. Saved apart, valid at the next apply,
    // like the tone controls. Balance −100 (only left) … +100 (only right); the quieter side goes down to silence at the end.
    public const string ExtrasKey = "eq.extras";
    private double balance; private bool mono, swap;
    public bool ShowEngineExtras => apo is IEngineExtras && apoStatus.IsEngine && Installed;
    public double Balance { get => balance; set { if (SetProperty(ref balance, Math.Clamp(Math.Round(value), -100, 100))) { SaveExtras(); OnPropertyChanged(nameof(BalanceText)); } } }
    public bool Mono { get => mono; set { if (SetProperty(ref mono, value)) SaveExtras(); } }
    public bool Swap { get => swap; set { if (SetProperty(ref swap, value)) SaveExtras(); } }
    public string BalanceText => balance == 0 ? text["Eq_Balance_Center"]
        : string.Format(text[balance < 0 ? "Eq_Balance_Left" : "Eq_Balance_Right"], Math.Abs(balance).ToString("0", CultureInfo.CurrentCulture));

    /// <summary>The quieter side's level in dB for a balance position (0 → 0 dB, ±100 → −60 dB, the engine's silence).</summary>
    public static double SideDb(double balance) => balance == 0 ? 0 : Math.Max(-60, 20 * Math.Log10(Math.Max(1e-3, 1 - Math.Abs(balance) / 100)));

    public EngineExtras CurrentExtras() => new(balance > 0 ? SideDb(balance) : 0, balance < 0 ? SideDb(balance) : 0, mono, swap);

    private void SaveExtras()
    {
        store.Set(ExtrasKey, string.Join(";", balance.ToString(CultureInfo.InvariantCulture), mono ? "1" : "0", swap ? "1" : "0"));
        if (apo is IEngineExtras e) e.Extras = CurrentExtras();
    }

    private void LoadExtras()
    {
        var parts = (store.Get(ExtrasKey) ?? "").Split(';');
        balance = parts.Length > 0 && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var b) ? Math.Clamp(b, -100, 100) : 0;
        mono = parts.Length > 1 && parts[1] == "1"; swap = parts.Length > 2 && parts[2] == "1";
        if (apo is IEngineExtras e) e.Extras = CurrentExtras();
    }

    private void LoadTone()
    {
        var parts = (store.Get(ToneKey) ?? "").Split(';');
        double Part(int i) => parts.Length > i && double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? Math.Clamp(v, -ToneLimit, ToneLimit) : 0;
        (toneBass, toneClarity, toneTreble) = (Part(0), Part(1), Part(2));
    }

    // Power: Lotus Sound's effect on or off in Equalizer APO. Off = our Include line leaves config.txt (same verified path as
    // Restaurar tudo); on = apply the current preset again. Both journaled and read back.
    private bool power;
    public bool Power { get => power; private set => SetProperty(ref power, value); }

    private void ReadPower() => Power = ApoConfig.HasInclude(apo.ReadConfig() ?? "");

    public async Task SetPowerAsync(bool on)
    {
        if (on == Power) return;
        Busy = true;
        try
        {
            if (on) { await ApplyAsync(); return; }
            var result = await service.RemoveAsync(CancellationToken.None);
            Status = text[result.State == CheckState.Ok ? "Eq_Power_Off" : "Eq_Power_OffFailed"];
        }
        finally { Busy = false; ReadPower(); RefreshChecks(); OnPropertyChanged(nameof(CanUndo)); }
    }

    /// <summary>Plays the test scenes (Testar com cenários); null = no sound.</summary>
    public LotusSound.Core.Health.ISoundPlayer? Player { get; init; }
    private readonly Dictionary<TestScenes.Scene, float[]> sceneCache = [];
    private TestScenes.Scene? playing;
    public TestScenes.Scene? Playing { get => playing; private set { if (SetProperty(ref playing, value)) OnPropertyChanged(nameof(IsPlaying)); } }
    public bool IsPlaying => playing is not null;

    /// <summary>Tap a scene: it loops; tap it again (or another, or leave the page): it stops. Only on a tap, never by itself.</summary>
    public void ToggleScene(TestScenes.Scene scene)
    {
        if (Player is null) return;
        if (playing == scene) { StopScene(); return; }
        Playing = scene;
        PlayScene();
    }

    /// <summary>The scene with the preset on screen applied by the app itself (a preview: Equalizer APO is not touched), at the same loudness.</summary>
    private void PlayScene()
    {
        if (Player is null || playing is not { } scene) return;
        if (!sceneCache.TryGetValue(scene, out var raw)) sceneCache[scene] = raw = TestScenes.Build(scene);
        Player.Loop(LotusSound.Core.Health.TestSounds.Wav(LotusSound.Core.Health.TestSounds.WithEq(raw, CurrentBands())));
    }

    public void StopScene() { if (playing is null) return; Player?.Stop(); Playing = null; }

    /// <summary>Live spectrum behind the curve (only while the Equalizer is on screen); null = none.</summary>
    public ISpectrumSource? Spectrum { get; init; }

    public ObservableCollection<EqPreset> Presets { get; } = [];
    public ObservableCollection<EqBandViewModel> Bands { get; } = [];
    public ObservableCollection<ApoDevice> Devices { get; } = [];
    public ObservableCollection<EqCheckRow> Checks { get; } = [];
    public IReadOnlyList<string> KindNames { get; }
    public ITextCatalog Text => text;

    public bool Installed => apoStatus.Installed && (!apoStatus.IsEngine || Device is { Registered: true });
    public bool NotInstalled => !Installed;
    public string ApoSummary => apoStatus.IsEngine
        ? (!apoStatus.Installed && Device is null ? text["Eq_Engine_Unavailable"]
            : EngineSetup is null && Device is not { Registered: true } ? text["Eq_Engine_Unavailable"]
            : Device is not { Registered: true } ? text["Eq_Engine_Missing"]
            : string.Format(text["Eq_Engine_Found"], apoStatus.Version ?? text["Eq_Unavailable"]))
        : !apoStatus.Installed ? text["Eq_Apo_Missing"] : string.Format(text["Eq_Apo_Found"], apoStatus.Version ?? text["Eq_Unavailable"]);

    // The Lotus Sound engine (Experimental): put on / take off the chosen output. One administrator prompt per action, done by the app's
    // elevated helper; the engine setup keeps a backup of every value it changes. Null when this build has no engine files.
    public Func<bool, string, Task<bool>>? EngineSetup { get; init; }
    public bool IsEngine => apoStatus.IsEngine;
    public bool CanInstallEngine => EngineSetup is not null && apoStatus.IsEngine && Device is { Registered: false };
    public bool CanRemoveEngine => EngineSetup is not null && apoStatus.IsEngine && Device is { Registered: true };
    public bool ShowOfficialSite => !apoStatus.IsEngine && !apoStatus.Installed;

    private void NotifyInstall()
    {
        foreach (var n in new[] { nameof(Installed), nameof(NotInstalled), nameof(ApoSummary), nameof(CanCompare), nameof(IsEngine), nameof(CanInstallEngine), nameof(CanRemoveEngine), nameof(ShowOfficialSite), nameof(ShowEngineExtras) })
            OnPropertyChanged(n);
    }

    public async Task InstallEngineAsync(bool install)
    {
        if (EngineSetup is null || Device is not { } device || Busy) return;
        Busy = true;
        Status = text[install ? "Eq_Engine_Installing" : "Eq_Engine_Removing"];
        try
        {
            var ok = await EngineSetup(install, "{" + device.DeviceMatch.Trim('{', '}') + "}");
            Activate();
            // Done only when the registry says so (read back), not when the helper says so.
            var on = Device is { Registered: true };
            Status = text[ok && on == install ? (install ? "Eq_Engine_Installed" : "Eq_Engine_Removed") : (install ? "Eq_Engine_InstallFailed" : "Eq_Engine_RemoveFailed")];
        }
        finally { Busy = false; }
    }
    public string Status { get => status; private set => SetProperty(ref status, value); }
    public bool Busy { get => busy; private set { if (SetProperty(ref busy, value)) OnPropertyChanged(nameof(NotBusy)); } }
    public bool NotBusy => !busy;
    public bool CanUndo => service.CanUndo;
    public bool CanAddBand => Bands.Count < EqPreset.MaxBands;
    public bool CanCompare => Installed && apo.CanWriteDirectly;
    public string PresetDescription => presetIndex >= 0 && presetIndex < Presets.Count ? Presets[presetIndex].Description : "";
    public string Name { get => name; set => SetProperty(ref name, value); }

    public int PresetIndex
    {
        get => presetIndex;
        set
        {
            if (value < 0 || value >= Presets.Count || !SetProperty(ref presetIndex, value)) return;
            Load(Presets[value]);
            store.Set(CurrentKey, Presets[value].Id);
            OnPropertyChanged(nameof(PresetDescription));
        }
    }

    public int DeviceIndex
    {
        get => deviceIndex;
        set
        {
            if (value < 0 || value >= Devices.Count || !SetProperty(ref deviceIndex, value)) return;
            store.Set(DeviceKey, Devices[value].EndpointId);
            RefreshChecks();
            NotifyInstall();
        }
    }

    public ApoDevice? Device => deviceIndex >= 0 && deviceIndex < Devices.Count ? Devices[deviceIndex] : null;

    public bool AutoPreamp
    {
        get => autoPreamp;
        set { if (SetProperty(ref autoPreamp, value)) { OnPropertyChanged(nameof(Preamp)); OnPropertyChanged(nameof(PreampText)); OnPropertyChanged(nameof(ManualPreamp)); } }
    }

    /// <summary>Only used with the automatic preamp off.</summary>
    public bool ManualPreamp => !autoPreamp;

    public double Preamp
    {
        get => autoPreamp ? EqMath.AutoPreamp(CurrentBands()) : manualPreamp;
        set { if (!autoPreamp && SetProperty(ref manualPreamp, Math.Clamp(Math.Round(value, 1), -30, 0))) OnPropertyChanged(nameof(PreampText)); }
    }

    public string PreampText => string.Format(text[autoPreamp ? "Eq_Preamp_Auto" : "Eq_Preamp_Manual"], Preamp.ToString("0.0", CultureInfo.CurrentCulture));

    /// <summary>Curve points in a 1000 × 200 box (x = log frequency, y = +15 dB at the top, −15 dB at the bottom).</summary>
    public IReadOnlyList<(double X, double Y)> Curve { get; private set; } = [];

    public static double X(double frequency) => Math.Log10(frequency / 20) / 3 * 1000;
    public static double Y(double gain) => 100 - Math.Clamp(gain, -15, 15) / 15 * 100;
    public static double FrequencyAt(double x) => 20 * Math.Pow(1000, Math.Clamp(x, 0, 1000) / 1000);
    public static double GainAt(double y) => Math.Round((100 - y) / 100 * 15, 1);

    public void Activate()
    {
        apoStatus = apo.Detect();
        loading = true;
        Devices.Clear();
        foreach (var d in apoStatus.Devices) Devices.Add(d);
        var saved = store.Get(DeviceKey);
        var index = Devices.ToList().FindIndex(d => d.EndpointId == saved);
        deviceIndex = -1;
        DeviceIndex = index >= 0 ? index : Devices.Count > 0 ? 0 : -1;
        if (presetIndex < 0)
        {
            var current = store.Get(CurrentKey);
            var p = Presets.ToList().FindIndex(x => x.Id == current);
            PresetIndex = p >= 0 ? p : 0;
        }
        loading = false;
        RefreshChecks();
        ReadPower();
        NotifyInstall();
        // Watch (prompt 7.5): Windows updated since the last apply → check everything again and say so.
        var lastBuild = store.Get(BuildKey);
        if (lastBuild is not null && lastBuild != windowsBuild) Status = string.Format(text["Eq_WindowsUpdated"], lastBuild, windowsBuild);
    }

    public void RefreshChecks()
    {
        if (loading) return;
        Checks.Clear();
        foreach (var c in service.Checks(Device))
            Checks.Add(new EqCheckRow(text["Eq_Check_" + c.Key], text["State_" + c.Result.State], c.Result.State,
                c.Result.State == CheckState.Ok ? c.Result.Reason ?? "" : text["Eq_Reason_" + (apoStatus.IsEngine && c.Result.Reason is "not-registered" or "not-installed" ? "engine-" + c.Result.Reason : c.Result.Reason)]));
    }

    public EqPreset CurrentPreset() => new(
        presetIndex >= 0 ? Presets[presetIndex].Id : "custom", presetIndex >= 0 ? Presets[presetIndex].Name : text["Eq_Custom"],
        PresetDescription, CurrentBands(), autoPreamp ? null : manualPreamp);

    private List<EqBand> CurrentBands() => Bands.Select(b => b.Band).Concat(ToneBands(toneBass, toneClarity, toneTreble)).ToList();

    private void Load(EqPreset preset)
    {
        Bands.Clear();
        var n = 1;
        foreach (var b in preset.Bands) Bands.Add(new EqBandViewModel(this, b, n++));
        autoPreamp = preset.Preamp is null;
        manualPreamp = preset.Preamp ?? 0;
        Name = preset.Name;
        BandChanged();
        PlayScene(); // hear the new preset at once
        OnPropertyChanged(nameof(AutoPreamp)); OnPropertyChanged(nameof(ManualPreamp));
    }

    internal void BandChanged()
    {
        Curve = EqMath.Frequencies(200).Select(f => (X(f), Y(EqMath.Response(CurrentBands(), f)))).ToList();
        OnPropertyChanged(nameof(Curve)); OnPropertyChanged(nameof(Preamp)); OnPropertyChanged(nameof(PreampText)); OnPropertyChanged(nameof(CanAddBand));
    }

    public void AddBand()
    {
        if (!CanAddBand) return;
        Bands.Add(new EqBandViewModel(this, new EqBand(FilterKind.Peaking, 1000, 0, 1), Bands.Count + 1));
        BandChanged();
    }

    public void RemoveBand(EqBandViewModel band)
    {
        Bands.Remove(band);
        for (var i = 0; i < Bands.Count; i++) Bands[i].Number = i + 1;
        BandChanged();
    }

    /// <summary>Text the confirmation dialog shows before anything is written (effect in one line).</summary>
    public string ConfirmText => string.Format(text["Eq_Confirm_Body"], CurrentPreset().Name, Device?.Name ?? text["Eq_AllOutputs"],
        EqMath.AutoPreamp(CurrentBands()).ToString("0.0", CultureInfo.CurrentCulture));

    public async Task ApplyAsync()
    {
        Busy = true;
        try
        {
            var outcome = await service.ApplyAsync(CurrentPreset(), Device, CancellationToken.None);
            Status = text["Eq_Apply_" + outcome];
            if (outcome == EqApplyOutcome.Applied) store.Set(BuildKey, windowsBuild);
        }
        finally { Busy = false; ReadPower(); RefreshChecks(); OnPropertyChanged(nameof(CanUndo)); }
    }

    public async Task UndoAsync()
    {
        Busy = true;
        try { Status = text[await service.UndoAsync(CancellationToken.None) ? "Eq_Undo_Done" : "Eq_Undo_Failed"]; }
        finally { Busy = false; RefreshChecks(); OnPropertyChanged(nameof(CanUndo)); }
    }

    /// <summary>A/B while the button is held: off = flat with the same loudness, on = the preset again.</summary>
    public async Task CompareAsync(bool withEq)
    {
        if (!CanCompare) { Status = text["Eq_Compare_Unavailable"]; return; }
        var ok = await service.CompareAsync(CurrentPreset(), Device, withEq, CancellationToken.None);
        Status = ok ? text[withEq ? "Eq_Compare_On" : "Eq_Compare_Off"] : text["Eq_Compare_Unavailable"];
    }

    public bool ImportAutoEq(string content, string fileName)
    {
        var result = AutoEqParser.Parse(content, Path.GetFileNameWithoutExtension(fileName));
        if (result.Preset is null) { Status = string.Format(text["Eq_Import_Failed"], string.Join(", ", result.Problems)); return false; }
        AddUserPreset(result.Preset);
        Status = result.Problems.Count == 0 ? string.Format(text["Eq_Import_Done"], result.Preset.Bands.Count)
            : string.Format(text["Eq_Import_Adjusted"], result.Preset.Bands.Count, string.Join(", ", result.Problems));
        return true;
    }

    public bool ImportFile(string json)
    {
        var p = EqFile.Import(json);
        if (p is null) { Status = text["Eq_ImportFile_Failed"]; return false; }
        AddUserPreset(p);
        Status = string.Format(text["Eq_ImportFile_Done"], p.Name);
        return true;
    }

    public string Export() => EqFile.Export(CurrentPreset() with { Name = string.IsNullOrWhiteSpace(Name) ? CurrentPreset().Name : Name });

    public void SaveAsMine()
    {
        var preset = CurrentPreset() with { Id = "user-" + Guid.NewGuid().ToString("N")[..8], Name = string.IsNullOrWhiteSpace(Name) ? text["Eq_Custom"] : Name.Trim(), Description = text["Eq_Mine"] };
        AddUserPreset(preset);
        Status = string.Format(text["Eq_Saved"], preset.Name);
    }

    private void AddUserPreset(EqPreset preset)
    {
        userPresets.Add(preset);
        store.Set(PresetsKey, EqFile.SaveList(userPresets));
        RebuildPresets();
        presetIndex = -1;
        PresetIndex = Presets.Count - 1;
    }

    private void RebuildPresets()
    {
        Presets.Clear();
        foreach (var p in EqPresets.BuiltIn(k => text[k]).Concat(userPresets)) Presets.Add(p);
    }
}
