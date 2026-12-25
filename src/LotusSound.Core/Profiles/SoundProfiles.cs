using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using LotusSound.Core.Abstractions;
using LotusSound.Core.Automation;
using LotusSound.Core.Domain;
using LotusSound.Core.Eq;
using LotusSound.Core.Localization;
using LotusSound.Core.QuickSwitch;
using LotusSound.Core.ViewModels;

namespace LotusSound.Core.Profiles;

/// <summary>
/// "Meus sons": a profile the player builds once (name, cover, where the sound plays, equalizer preset) and picks on Início
/// with one tap. Cover = "art:&lt;palette&gt;:&lt;motif&gt;" (built-in art) or "file:&lt;name&gt;" (an image copied into the app's covers folder).
/// </summary>
public sealed record SoundProfile(string Id, string Name, string Cover, string? Target, string? TargetName, string? PresetId)
{
    public static readonly string[] Palettes =
        ["footsteps", "footsteps_strong", "cinema", "voice", "bass", "night", "openworld", "racing", "music", "soft_treble", "small_speakers", "neutral"];
    public static readonly string[] Motifs = ["waves", "rings", "stripes", "plain"];
    /// <summary>Illustrations drawn over the cover (game themes; "none" = only the colour and the motif).</summary>
    public static readonly string[] Arts = ["headphones", "speaker", "controller", "crosshair", "music", "film", "chat", "car", "moon", "lotus", "bolt", "none"];
    public static string Art(int palette, int motif, int art = 0) =>
        $"art:{Palettes[palette % Palettes.Length]}:{Motifs[motif % Motifs.Length]}:{Arts[art % Arts.Length]}";

    /// <summary>A fitting illustration for a preset, so a new sound looks right without the player choosing.</summary>
    public static int ArtFor(string? presetId) => presetId switch
    {
        "footsteps" or "footsteps_strong" => 3, "cinema" => 5, "voice" => 6, "bass" => 1, "night" => 8, "openworld" => 9,
        "racing" => 7, "music" => 4, "soft_treble" => 0, "small_speakers" => 1, _ => 2,
    };
}

public static class SoundProfileStore
{
    public const string Key = "sound.profiles", ActiveKey = "sound.profile.active";
    public const int Max = 12;
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = false };

    public static List<SoundProfile> Load(ISettingsStore store)
    {
        try { return JsonSerializer.Deserialize<List<SoundProfile>>(store.Get(Key) ?? "[]", Options)?.Where(p => !string.IsNullOrWhiteSpace(p.Id)).Take(Max).ToList() ?? []; }
        catch (JsonException) { return []; }
    }

    public static void Save(ISettingsStore store, IEnumerable<SoundProfile> profiles) => store.Set(Key, JsonSerializer.Serialize(profiles.Take(Max), Options));
}

/// <summary>One profile card on Início.</summary>
public sealed partial class SoundProfileItem(SoundProfile profile, string subtitle) : ObservableObject
{
    private bool active;
    public SoundProfile Profile { get; } = profile;
    public string Subtitle { get; } = subtitle;
    public bool Active { get => active; set => SetProperty(ref active, value); }
}

/// <summary>
/// Início › Meus sons. Activating runs the same verified actions as the Automation (output switch read back, preset written and
/// read back, never asking for administrator from here); the result line says what really happened.
/// </summary>
public sealed class SoundProfilesViewModel(IAutomationActions actions, QuickSwitchService quick, ISettingsStore store, ITextCatalog text,
    IAppLog log, string coversFolder) : ObservableObject
{
    private string status = "";
    private bool busy;

    public ObservableCollection<SoundProfileItem> Items { get; } = [];
    public string CoversFolder { get; } = coversFolder;
    public string Status { get => status; private set => SetProperty(ref status, value); }
    public bool Busy { get => busy; private set => SetProperty(ref busy, value); }
    public bool CanAdd => Items.Count < SoundProfileStore.Max;
    public bool IsEmpty => Items.Count == 0;
    public string this[string key] => text[key];

    public IReadOnlyList<EqPreset> Presets() =>
        EqPresets.BuiltIn(k => text[k]).Concat(EqFile.LoadList(store.Get(EqualizerViewModel.PresetsKey))).ToList();

    public Task<IReadOnlyList<SwitchTarget>> TargetsAsync() => quick.TargetsAsync(CancellationToken.None);

    public void Load()
    {
        var active = store.Get(SoundProfileStore.ActiveKey);
        var presets = Presets();
        Items.Clear();
        foreach (var p in SoundProfileStore.Load(store))
            Items.Add(new SoundProfileItem(p, Subtitle(p, presets)) { Active = p.Id == active });
        OnPropertyChanged(nameof(CanAdd)); OnPropertyChanged(nameof(IsEmpty));
    }

    private string Subtitle(SoundProfile p, IReadOnlyList<EqPreset> presets)
    {
        var where = p.TargetName ?? text["Profile_AnyOutput"];
        var eq = p.PresetId is null ? null : presets.FirstOrDefault(x => x.Id == p.PresetId)?.Name;
        return eq is null ? where : $"{where} · {eq}";
    }

    public void Save(SoundProfile profile)
    {
        var list = SoundProfileStore.Load(store);
        var i = list.FindIndex(p => p.Id == profile.Id);
        if (i >= 0) list[i] = profile; else if (list.Count < SoundProfileStore.Max) list.Add(profile);
        SoundProfileStore.Save(store, list);
        Load();
    }

    public void Delete(string id)
    {
        var list = SoundProfileStore.Load(store);
        var removed = list.Find(p => p.Id == id);
        list.RemoveAll(p => p.Id == id);
        SoundProfileStore.Save(store, list);
        if (store.Get(SoundProfileStore.ActiveKey) == id) store.Set(SoundProfileStore.ActiveKey, "");
        // A custom cover image goes with its profile.
        if (removed?.Cover is { } c && c.StartsWith("file:", StringComparison.Ordinal))
            try { File.Delete(Path.Combine(CoversFolder, Path.GetFileName(c[5..]))); } catch (IOException) { }
        Load();
    }

    /// <summary>Output first (so the preset lands where the sound now plays), then the preset. Each step is checked on its own.</summary>
    public async Task<bool> ActivateAsync(SoundProfile profile)
    {
        if (Busy) return false;
        Busy = true;
        var problems = new List<string>();
        try
        {
            if (profile.Target is { } target)
            {
                var r = await actions.RunAsync(new AutomationAction(ActionKind.ActivateOutput, target), CancellationToken.None);
                if (r.State != CheckState.Ok) problems.Add(r.Reason == "output-not-present" ? string.Format(text["Profile_OutputMissing"], profile.TargetName) : text["Profile_OutputFailed"]);
            }
            if (profile.PresetId is { } preset)
            {
                var r = await actions.RunAsync(new AutomationAction(ActionKind.EqPreset, preset), CancellationToken.None);
                if (r.State != CheckState.Ok) problems.Add(text[r.Reason switch
                {
                    "apo-not-installed" => "Profile_EqMissing",
                    "needs-admin" => "Profile_EqAdmin",
                    _ => "Profile_EqFailed",
                }]);
            }
        }
        catch (Exception ex) { log.Warning("Sound profile failed", ex); problems.Add(text["Profile_Unexpected"]); }
        finally { Busy = false; }
        store.Set(SoundProfileStore.ActiveKey, profile.Id);
        foreach (var item in Items) item.Active = item.Profile.Id == profile.Id;
        Status = problems.Count == 0 ? string.Format(text["Profile_Done"], profile.Name) : string.Join(" ", problems);
        return problems.Count == 0;
    }
}
