using System.Text.Json;
using System.Text.Json.Serialization;
using LotusSound.Core.Abstractions;
using LotusSound.Core.Domain;

namespace LotusSound.Core.Automation;

public enum TriggerKind { AppStarted, AppClosed, AppForeground, AppBackground, DeviceConnected, DeviceDisconnected, DefaultChanged, ProfileActivated }

public enum ActionKind { ActivateOutput, AppVolume, GroupVolume, EqPreset, ActivateProfile }

/// <summary>Target: a program name ("cs2"), the word "@game" (any program in a game folder), an output id or a profile id.</summary>
public sealed record Trigger(TriggerKind Kind, string Target);

/// <summary>Target: output key (as QuickSwitch names it), program, group, preset id or profile id. Value: volume 0–100 when it applies.</summary>
public sealed record AutomationAction(ActionKind Kind, string Target, int Value = 0);

public sealed record AutomationRule(string Id, string Name, bool Enabled, int Priority, Trigger Trigger, IReadOnlyList<AutomationAction> Actions);

public sealed record AutomationProfile(string Id, string Name, IReadOnlyList<AutomationAction> Actions);

/// <summary>Something that happened. Program events carry the process name and its exe path (for "@game").</summary>
public sealed record AutomationEvent(TriggerKind Kind, string Target, string? Path = null);

public sealed record AutomationRun(DateTimeOffset At, string RuleName, string What, CheckResult Result);

/// <summary>Carries out one action and says whether it was confirmed (the same services as the screens).</summary>
public interface IAutomationActions
{
    Task<CheckResult> RunAsync(AutomationAction action, CancellationToken cancellation);
}

/// <summary>
/// Rules engine (prompt 7.6), testable without Windows: priority, 1.5 s debounce per rule, loop protection (more than 5 runs of the
/// same rule in a minute pauses it with a WARNING), every run recorded. Rules only run while it is enabled (tray mode on).
/// </summary>
public sealed class AutomationEngine(IAutomationActions actions, TimeProvider clock, IAppLog log)
{
    public static readonly TimeSpan Debounce = TimeSpan.FromSeconds(1.5);
    public const int MaxRunsPerMinute = 5;
    private readonly Dictionary<string, (AutomationEvent Event, DateTimeOffset Due)> pending = [];
    private readonly Dictionary<string, List<DateTimeOffset>> runs = [];
    private readonly HashSet<string> paused = [];
    private readonly List<AutomationRun> history = [];
    private IReadOnlyList<AutomationRule> rules = [];
    private IReadOnlyList<AutomationProfile> profiles = [];
    private int depth;

    public bool Enabled { get; set; }
    public IReadOnlyList<AutomationRun> History => history;
    public IReadOnlySet<string> Paused => paused;
    public bool HasPending => pending.Count > 0;
    public event EventHandler<AutomationRun>? Ran;

    public void Load(IReadOnlyList<AutomationRule> newRules, IReadOnlyList<AutomationProfile> newProfiles)
    {
        rules = newRules; profiles = newProfiles;
        paused.RemoveWhere(id => !rules.Any(r => r.Id == id && r.Enabled));
    }

    public void Resume(string ruleId) { paused.Remove(ruleId); runs.Remove(ruleId); }

    public static bool Matches(Trigger trigger, AutomationEvent e) =>
        trigger.Kind == e.Kind && (trigger.Target == "*" || string.Equals(trigger.Target, e.Target, StringComparison.OrdinalIgnoreCase)
            || trigger.Target == "@game" && e.Path is not null && Mixer.SessionGrouper.Classify(new Mixer.AudioSession("", 0, e.Target, e.Path, e.Target, false, 1, false), _ => null) == Mixer.MixerGroup.Game);

    /// <summary>An event arrived: every matching rule waits for 1.5 s of quiet before it runs (the latest event wins).</summary>
    public void Handle(AutomationEvent e)
    {
        if (!Enabled) return;
        foreach (var rule in rules.Where(r => r.Enabled && Matches(r.Trigger, e))) pending[rule.Id] = (e, clock.GetUtcNow() + Debounce);
    }

    /// <summary>Runs the rules whose quiet time is over, highest priority first. The host calls it on a short timer only while something is pending.</summary>
    public async Task TickAsync(CancellationToken cancellation)
    {
        var now = clock.GetUtcNow();
        var due = pending.Where(p => p.Value.Due <= now).Select(p => rules.FirstOrDefault(r => r.Id == p.Key)).OfType<AutomationRule>()
            .OrderByDescending(r => r.Priority).ToList();
        foreach (var rule in due)
        {
            pending.Remove(rule.Id);
            if (!Enabled || paused.Contains(rule.Id)) continue;
            var times = runs.TryGetValue(rule.Id, out var t) ? t : runs[rule.Id] = [];
            times.RemoveAll(x => now - x > TimeSpan.FromMinutes(1));
            if (times.Count >= MaxRunsPerMinute)
            {
                paused.Add(rule.Id);
                Record(rule.Name, "paused", CheckResult.Warning("loop-protection"));
                continue;
            }
            times.Add(now);
            await RunActionsAsync(rule.Name, rule.Actions, cancellation);
        }
    }

    /// <summary>A profile by hand (screen or tray) or from a rule.</summary>
    public async Task<bool> ActivateProfileAsync(string profileId, CancellationToken cancellation)
    {
        if (profiles.FirstOrDefault(p => p.Id == profileId) is not { } profile) return false;
        await RunActionsAsync(profile.Name, profile.Actions, cancellation);
        Handle(new AutomationEvent(TriggerKind.ProfileActivated, profileId));
        return true;
    }

    private async Task RunActionsAsync(string name, IReadOnlyList<AutomationAction> list, CancellationToken cancellation)
    {
        if (++depth > 3) { depth--; Record(name, "profile", CheckResult.Warning("profile-loop")); return; } // a profile that activates itself
        try
        {
            foreach (var action in list)
            {
                CheckResult result;
                if (action.Kind == ActionKind.ActivateProfile)
                    result = await ActivateProfileAsync(action.Target, cancellation) ? CheckResult.Ok() : CheckResult.Failure("unknown-profile");
                else
                {
                    try { result = await actions.RunAsync(action, cancellation); }
                    catch (Exception ex) { log.Warning($"Automation action {action.Kind} failed", ex); result = CheckResult.Failure("exception"); }
                }
                Record(name, $"{action.Kind}:{action.Target}", result);
            }
        }
        finally { depth--; }
    }

    private void Record(string name, string what, CheckResult result)
    {
        var run = new AutomationRun(clock.GetUtcNow(), name, what, result);
        history.Insert(0, run);
        if (history.Count > 50) history.RemoveAt(history.Count - 1);
        log.Info($"Automation: {name} {what} -> {result.State} {result.Reason}");
        Ran?.Invoke(this, run);
    }
}

/// <summary>Saved rules and profiles (settings JSON). First use: three editable profiles and example rules, all rules OFF.</summary>
public static class AutomationStore
{
    public const string RulesKey = "automation.rules", ProfilesKey = "automation.profiles", EnabledKey = "automation.enabled";
    private static readonly JsonSerializerOptions Options = new() { Converters = { new JsonStringEnumConverter() } };

    public static IReadOnlyList<AutomationProfile> DefaultProfiles(Func<string, string> text) =>
    [
        new("play", text("Auto_Profile_play"), [new(ActionKind.EqPreset, "footsteps"), new(ActionKind.GroupVolume, "Game", 100), new(ActionKind.GroupVolume, "Media", 40)]),
        new("work", text("Auto_Profile_work"), [new(ActionKind.EqPreset, "voice"), new(ActionKind.GroupVolume, "Chat", 100), new(ActionKind.GroupVolume, "Media", 60)]),
        new("movie", text("Auto_Profile_movie"), [new(ActionKind.EqPreset, "cinema"), new(ActionKind.GroupVolume, "Media", 100), new(ActionKind.GroupVolume, "Chat", 50)]),
    ];

    public static IReadOnlyList<AutomationRule> ExampleRules(Func<string, string> text) =>
    [
        new("ex-game-open", text("Auto_Example_gameOpen"), false, 10, new(TriggerKind.AppForeground, "@game"), [new(ActionKind.ActivateProfile, "play")]),
        new("ex-game-close", text("Auto_Example_gameClose"), false, 5, new(TriggerKind.AppClosed, "@game"), [new(ActionKind.ActivateProfile, "work")]),
        new("ex-discord", text("Auto_Example_discord"), false, 1, new(TriggerKind.AppStarted, "Discord"), [new(ActionKind.ActivateOutput, "realtek:Headphones")]),
    ];

    public static List<T> Load<T>(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<T>>(json, Options) ?? []; }
        catch (JsonException) { return []; }
    }

    public static string Save<T>(IEnumerable<T> items) => JsonSerializer.Serialize(items, Options);
}

/// <summary>Turns two readings into events (pure, tested): programs that started/closed and outputs that came/went or became default.</summary>
public static class AutomationEvents
{
    public static IEnumerable<AutomationEvent> Programs(IReadOnlyDictionary<int, (string Name, string? Path)> before, IReadOnlyDictionary<int, (string Name, string? Path)> after)
    {
        var beforeNames = before.Values.Select(v => v.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var afterNames = after.Values.Select(v => v.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // By name: a program with several processes (browser, Discord) starts when the first appears and closes when the last goes.
        foreach (var (name, path) in after.Values.Where(v => !beforeNames.Contains(v.Name)).DistinctBy(v => v.Name.ToLowerInvariant()))
            yield return new(TriggerKind.AppStarted, name, path);
        foreach (var (name, path) in before.Values.Where(v => !afterNames.Contains(v.Name)).DistinctBy(v => v.Name.ToLowerInvariant()))
            yield return new(TriggerKind.AppClosed, name, path);
    }

    public static IEnumerable<AutomationEvent> Outputs(Audio.RawSnapshot before, Audio.RawSnapshot after)
    {
        static Dictionary<string, string> Active(Audio.RawSnapshot s) => s.Endpoints.Where(e => e.State == 1).ToDictionary(e => e.Id, e => e.Name);
        var b = Active(before); var a = Active(after);
        foreach (var (id, name) in a.Where(x => !b.ContainsKey(x.Key))) yield return new(TriggerKind.DeviceConnected, name, id);
        foreach (var (id, name) in b.Where(x => !a.ContainsKey(x.Key))) yield return new(TriggerKind.DeviceDisconnected, name, id);
        if (after.DefaultId is { } d && d != before.DefaultId)
            yield return new(TriggerKind.DefaultChanged, after.Endpoints.FirstOrDefault(e => e.Id == d)?.Name ?? d, d);
    }
}
