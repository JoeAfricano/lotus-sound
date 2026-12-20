using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using LotusSound.Core.Abstractions;
using LotusSound.Core.Localization;
using LotusSound.Core.Mixer;

namespace LotusSound.Core.ViewModels;

public sealed class MixerAppViewModel(MixerViewModel owner, string key, string name, string processName) : ObservableObject
{
    private int volume, groupIndex;
    private bool muted, quiet;
    private double peak;

    public string Key { get; } = key;
    public string Name { get; private set; } = name;
    public string ProcessName { get; } = processName;
    public string AutomationId => "App_" + ProcessName;
    public double Peak { get => peak; set => SetProperty(ref peak, value); }

    public int Volume
    {
        get => volume;
        set { if (SetProperty(ref volume, Math.Clamp(value, 0, 100)) && !quiet) owner.AppVolumeChanged(this); }
    }

    public bool Muted
    {
        get => muted;
        set { if (SetProperty(ref muted, value) && !quiet) owner.AppMuteChanged(this); }
    }

    /// <summary>Index in MixerViewModel.GroupNames; choosing another group moves the program and is remembered.</summary>
    public int GroupIndex
    {
        get => groupIndex;
        set { if (value >= 0 && SetProperty(ref groupIndex, value) && !quiet) owner.Move(this, (MixerGroup)value); }
    }

    internal void Show(int newVolume, bool newMuted, MixerGroup group)
    {
        quiet = true;
        Volume = newVolume; Muted = newMuted; GroupIndex = (int)group;
        quiet = false;
    }
}

public sealed class MixerGroupViewModel(MixerViewModel owner, MixerGroup group, string title, string glyph) : ObservableObject
{
    private int volume = 100;
    private bool muted, quiet;

    public MixerGroup Group { get; } = group;
    public string Title { get; } = title;
    public string Glyph { get; } = glyph;
    public string AutomationId => "Group_" + Group;
    public ObservableCollection<MixerAppViewModel> Apps { get; } = [];
    public bool HasApps => Apps.Count > 0;

    /// <summary>Moving the group slider sets every program of the group to that volume.</summary>
    public int Volume
    {
        get => volume;
        set { if (SetProperty(ref volume, Math.Clamp(value, 0, 100)) && !quiet) owner.GroupVolumeChanged(this); }
    }

    public bool Muted
    {
        get => muted;
        set { if (SetProperty(ref muted, value) && !quiet) owner.GroupMuteChanged(this); }
    }

    internal void Show()
    {
        quiet = true;
        if (Apps.Count > 0) { Volume = (int)Math.Round(Apps.Average(a => a.Volume)); Muted = Apps.All(a => a.Muted); }
        quiet = false;
        OnPropertyChanged(nameof(HasApps));
    }
}

/// <summary>
/// Mixer (M6): programs playing on the current output, grouped as Jogo / Chat / Mídia / Sistema / Outros, with volume and mute per
/// program and per group, ChatMix and live meters. The list and the meters only refresh while the Mixer is on screen.
/// </summary>
public sealed class MixerViewModel : ObservableObject
{
    public const string OriginalsKey = "mixer.chatmix.originals", MixKey = "mixer.chatmix";
    private readonly IAudioSessionBackend backend;
    private readonly ISettingsStore store;
    private readonly ITextCatalog text;
    private readonly IAppLog log;
    private readonly Dictionary<string, float> originals;
    private IReadOnlyList<AudioSession> sessions = [];
    private int mix;
    private string status = "";
    private bool readFailed;

    public MixerViewModel(IAudioSessionBackend backend, ISettingsStore store, ITextCatalog text, IAppLog log)
    {
        this.backend = backend; this.store = store; this.text = text; this.log = log;
        originals = Load();
        mix = int.TryParse(store.Get(MixKey), out var saved) ? Math.Clamp(saved, -100, 100) : 0;
        Groups =
        [
            new(this, MixerGroup.Game, text["Mixer_Group_Game"], "\uE7FC"),
            new(this, MixerGroup.Chat, text["Mixer_Group_Chat"], "\uE8BD"),
            new(this, MixerGroup.Media, text["Mixer_Group_Media"], "\uE8D6"),
            new(this, MixerGroup.System, text["Mixer_Group_System"], "\uE770"),
            new(this, MixerGroup.Other, text["Mixer_Group_Other"], "\uE712"),
        ];
        GroupNames = Groups.Select(g => g.Title).ToList();
    }

    public IReadOnlyList<MixerGroupViewModel> Groups { get; }
    public IReadOnlyList<string> GroupNames { get; }
    public string Heading => text["Mixer_Heading"];
    public string Tagline => text["Mixer_Tagline"];
    public string ChatMixTitle => text["Mixer_ChatMix_Title"];
    public string ChatMixHelp => text["Mixer_ChatMix_Help"];
    public string GameEnd => text["Mixer_ChatMix_Game"];
    public string ChatEnd => text["Mixer_ChatMix_Chat"];
    public string ResetLabel => text["Mixer_ChatMix_Reset"];
    public string EmptyText => text["Mixer_Empty"];
    public string MoveLabel => text["Mixer_Move"];
    public bool IsEmpty => Groups.All(g => !g.HasApps);
    public string Status { get => status; private set => SetProperty(ref status, value); }

    public int Mix
    {
        get => mix;
        set
        {
            value = Math.Clamp(value, -100, 100);
            if (!SetProperty(ref mix, value)) return;
            store.Set(MixKey, value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            OnPropertyChanged(nameof(MixText));
            _ = ApplyMixAsync();
        }
    }

    public string MixText => mix == 0 ? text["Mixer_ChatMix_Center"]
        : string.Format(text[mix < 0 ? "Mixer_ChatMix_ToGame" : "Mixer_ChatMix_ToChat"], Math.Abs(mix));

    public async Task RefreshAsync()
    {
        try
        {
            sessions = await backend.ReadAsync(CancellationToken.None);
            readFailed = false;
        }
        catch (Exception ex)
        {
            if (!readFailed) log.Warning("Mixer: sessions could not be read", ex);
            readFailed = true;
            Status = text["Mixer_ReadFailed"];
            return;
        }
        Rebuild();
        Status = "";
        if (mix != 0) await ApplyMixAsync(); // new programs follow the ChatMix too
    }

    public async Task UpdatePeaksAsync()
    {
        IReadOnlyDictionary<string, float> peaks;
        try { peaks = await backend.PeaksAsync(CancellationToken.None); } catch (Exception) { return; }
        foreach (var app in Groups.SelectMany(g => g.Apps)) app.Peak = peaks.TryGetValue(app.Key, out var p) ? p : 0;
    }

    private MixerGroup GroupOf(AudioSession s) => SessionGrouper.Classify(s, store.Get);

    private void Rebuild()
    {
        var byKey = Groups.SelectMany(g => g.Apps).ToDictionary(a => a.Key);
        var seen = new HashSet<string>();
        foreach (var s in sessions)
        {
            seen.Add(s.Key);
            var group = GroupOf(s);
            var target = Groups[(int)group];
            if (!byKey.TryGetValue(s.Key, out var app))
            {
                app = new MixerAppViewModel(this, s.Key, s.IsSystem ? text["Mixer_SystemSounds"] : s.DisplayName, s.ProcessName);
                byKey[s.Key] = app;
            }
            foreach (var g in Groups) if (g != target) g.Apps.Remove(app);
            if (!target.Apps.Contains(app)) target.Apps.Add(app);
            app.Show((int)Math.Round(Shown(s) * 100), s.Muted, group);
        }
        foreach (var g in Groups)
        {
            foreach (var gone in g.Apps.Where(a => !seen.Contains(a.Key)).ToList()) g.Apps.Remove(gone);
            g.Show();
        }
        OnPropertyChanged(nameof(IsEmpty));
    }

    // With ChatMix away from the centre, the slider shows the volume the user chose (the original), not the lowered one.
    private float Shown(AudioSession s) => mix != 0 && originals.TryGetValue(Id(s.ProcessName), out var o) ? o : s.Volume;

    internal async void AppVolumeChanged(MixerAppViewModel app)
    {
        var chosen = app.Volume / 100f;
        var group = (MixerGroup)app.GroupIndex;
        if (mix != 0 && group is MixerGroup.Game or MixerGroup.Chat) { originals[Id(app.ProcessName)] = chosen; Save(); chosen *= ChatMix.Factor(group, mix); }
        await SetAsync(() => backend.SetVolumeAsync(app.Key, chosen, CancellationToken.None));
        Groups[app.GroupIndex].Show();
    }

    internal async void AppMuteChanged(MixerAppViewModel app)
    {
        await SetAsync(() => backend.SetMuteAsync(app.Key, app.Muted, CancellationToken.None));
        Groups[app.GroupIndex].Show();
    }

    internal void GroupVolumeChanged(MixerGroupViewModel group)
    {
        var volume = group.Volume; // read once: each program updates the group while the loop runs
        foreach (var app in group.Apps.ToList()) app.Volume = volume;
    }

    internal void GroupMuteChanged(MixerGroupViewModel group)
    {
        var muted = group.Muted;
        foreach (var app in group.Apps.ToList()) app.Muted = muted;
    }

    /// <summary>The user put a program in another group: remembered by program name, used every time it plays again.</summary>
    internal void Move(MixerAppViewModel app, MixerGroup group)
    {
        store.Set(SessionGrouper.OverridePrefix + app.ProcessName.ToLowerInvariant(), group.ToString());
        log.Info($"Mixer: {app.ProcessName} -> {group}");
        Rebuild();
        if (mix != 0) _ = ApplyMixAsync();
    }

    /// <summary>Back to the centre: every program gets the volume it had before ChatMix moved.</summary>
    public async Task ResetMixAsync()
    {
        mix = 0;
        store.Set(MixKey, "0");
        OnPropertyChanged(nameof(Mix)); OnPropertyChanged(nameof(MixText));
        await ApplyMixAsync();
    }

    private async Task ApplyMixAsync()
    {
        var current = mix;
        foreach (var s in sessions)
        {
            var group = GroupOf(s);
            if (group is not (MixerGroup.Game or MixerGroup.Chat)) continue;
            if (!originals.ContainsKey(Id(s.ProcessName))) originals[Id(s.ProcessName)] = s.Volume; // saved before the first change, to restore later
            var target = originals[Id(s.ProcessName)] * ChatMix.Factor(group, current);
            if (Math.Abs(target - s.Volume) > 0.005f) await SetAsync(() => backend.SetVolumeAsync(s.Key, target, CancellationToken.None));
        }
        if (current == 0) originals.Clear(); // centre reached: originals are back, nothing left to restore
        Save();
        try { sessions = await backend.ReadAsync(CancellationToken.None); } catch (Exception) { /* next refresh */ }
    }

    private async Task SetAsync(Func<Task<bool>> change)
    {
        bool ok;
        try { ok = await change(); }
        catch (Exception ex) { log.Warning("Mixer change failed", ex); ok = false; }
        Status = ok ? "" : text["Mixer_SetFailed"];
    }

    // Originals are kept per program name: they survive the program (and Lotus Sound) restarting while ChatMix is away from the centre.
    private static string Id(string processName) => processName.ToLowerInvariant();

    private Dictionary<string, float> Load()
    {
        try { return JsonSerializer.Deserialize<Dictionary<string, float>>(store.Get(OriginalsKey) ?? "{}") ?? []; }
        catch (JsonException) { return []; }
    }

    private void Save() => store.Set(OriginalsKey, JsonSerializer.Serialize(originals));
}
