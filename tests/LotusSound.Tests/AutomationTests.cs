using LotusSound.Core.Abstractions;
using LotusSound.Core.Audio;
using LotusSound.Core.Automation;
using LotusSound.Core.Domain;
using LotusSound.Core.Localization;
using LotusSound.Core.ViewModels;

namespace LotusSound.Tests;

public class AutomationTests
{
    private sealed class Quiet : IAppLog { public void Info(string m) { } public void Warning(string m, Exception? e = null) { } }
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
        public void Advance(double seconds) => Now = Now.AddSeconds(seconds);
    }
    private sealed class Actions : IAutomationActions
    {
        public readonly List<AutomationAction> Done = [];
        public Task<CheckResult> RunAsync(AutomationAction a, CancellationToken c) { Done.Add(a); return Task.FromResult(CheckResult.Ok()); }
    }
    private sealed class Settings : ISettingsStore
    {
        public readonly Dictionary<string, string> Values = [];
        public string? Get(string key) => Values.GetValueOrDefault(key);
        public void Set(string key, string value) => Values[key] = value;
    }

    private static AutomationRule Rule(string id, TriggerKind kind, string target, int priority, params AutomationAction[] actions) =>
        new(id, id, true, priority, new Trigger(kind, target), actions);

    [Fact]
    public async Task Rules_wait_for_quiet_run_by_priority_and_only_when_enabled()
    {
        var clock = new Clock(); var actions = new Actions();
        var engine = new AutomationEngine(actions, clock, new Quiet());
        engine.Load([Rule("low", TriggerKind.AppStarted, "cs2", 1, new AutomationAction(ActionKind.EqPreset, "footsteps")),
                     Rule("high", TriggerKind.AppStarted, "CS2", 9, new AutomationAction(ActionKind.ActivateOutput, "realtek:Headphones"))], []);
        engine.Handle(new(TriggerKind.AppStarted, "cs2"));
        Assert.False(engine.HasPending); // off: nothing even waits

        engine.Enabled = true;
        engine.Handle(new(TriggerKind.AppStarted, "cs2"));
        clock.Advance(1);
        engine.Handle(new(TriggerKind.AppStarted, "cs2")); // a burst: the wait starts again
        clock.Advance(1);
        await engine.TickAsync(CancellationToken.None);
        Assert.Empty(actions.Done);
        clock.Advance(0.6);
        await engine.TickAsync(CancellationToken.None);
        Assert.Equal([ActionKind.ActivateOutput, ActionKind.EqPreset], actions.Done.Select(a => a.Kind));
        Assert.Equal(2, engine.History.Count);
    }

    [Fact]
    public async Task A_rule_that_runs_more_than_five_times_a_minute_is_paused_with_a_warning()
    {
        var clock = new Clock(); var actions = new Actions();
        var engine = new AutomationEngine(actions, clock, new Quiet()) { Enabled = true };
        engine.Load([Rule("flip", TriggerKind.DefaultChanged, "*", 0, new AutomationAction(ActionKind.ActivateOutput, "x"))], []);
        for (var i = 0; i < 7; i++)
        {
            engine.Handle(new(TriggerKind.DefaultChanged, "Alto-falantes"));
            clock.Advance(2);
            await engine.TickAsync(CancellationToken.None);
        }
        Assert.Equal(5, actions.Done.Count);
        Assert.Contains("flip", engine.Paused);
        Assert.Equal(CheckState.Warning, engine.History[0].Result.State);
        engine.Resume("flip");
        Assert.Empty(engine.Paused);
    }

    [Fact]
    public async Task Profiles_run_their_actions_and_a_profile_that_calls_itself_stops()
    {
        var clock = new Clock(); var actions = new Actions();
        var engine = new AutomationEngine(actions, clock, new Quiet()) { Enabled = true };
        engine.Load([], [new("loop", "Laço", [new(ActionKind.GroupVolume, "Game", 80), new(ActionKind.ActivateProfile, "loop")])]);
        Assert.True(await engine.ActivateProfileAsync("loop", CancellationToken.None));
        Assert.Equal(3, actions.Done.Count); // three levels, then the loop guard
        Assert.Contains(engine.History, r => r.Result.Reason == "profile-loop");
        Assert.False(await engine.ActivateProfileAsync("missing", CancellationToken.None));
    }

    [Fact]
    public void Any_game_matches_programs_in_game_folders_only()
    {
        var t = new Trigger(TriggerKind.AppForeground, "@game");
        Assert.True(AutomationEngine.Matches(t, new(TriggerKind.AppForeground, "cs2", @"D:\SteamLibrary\steamapps\common\cs2\cs2.exe")));
        Assert.False(AutomationEngine.Matches(t, new(TriggerKind.AppForeground, "chrome", @"C:\Program Files\Google\Chrome\chrome.exe")));
        Assert.False(AutomationEngine.Matches(t, new(TriggerKind.AppClosed, "cs2", @"D:\SteamLibrary\steamapps\common\cs2\cs2.exe")));
    }

    [Fact]
    public void Readings_become_events()
    {
        var before = new Dictionary<int, (string, string?)> { [1] = ("Discord", null), [2] = ("Discord", null), [3] = ("chrome", null) };
        var after = new Dictionary<int, (string, string?)> { [2] = ("Discord", null), [4] = ("cs2", "x"), [5] = ("cs2", "x") };
        var events = AutomationEvents.Programs(before, after).ToList();
        Assert.Equal([(TriggerKind.AppStarted, "cs2"), (TriggerKind.AppClosed, "chrome")], events.Select(e => (e.Kind, e.Target)));

        static RawEndpoint E(string id, string name, uint state) => new(id, name, null, null, state, null, null, null);
        var a = new RawSnapshot([E("a", "Alto-falantes", 1), E("h", "HDMI", 4)], "a", "a");
        var b = new RawSnapshot([E("a", "Alto-falantes", 1), E("h", "HDMI", 1)], "h", "h");
        Assert.Equal([(TriggerKind.DeviceConnected, "HDMI"), (TriggerKind.DefaultChanged, "HDMI")], AutomationEvents.Outputs(a, b).Select(e => (e.Kind, e.Target)));
    }

    [Fact]
    public void Screen_model_starts_off_with_example_rules_off_and_needs_tray_mode()
    {
        var tray = false; var settings = new Settings();
        var engine = new AutomationEngine(new Actions(), new Clock(), new Quiet());
        var vm = new AutomationViewModel(engine, settings, new TextCatalog("pt-BR"), () => tray);
        Assert.False(vm.Enabled);
        Assert.Equal(3, vm.Rules.Count);
        Assert.All(vm.Rules, r => Assert.False(r.Enabled));
        Assert.Equal(["Jogar", "Trabalhar", "Filme"], vm.Profiles.Select(p => p.Name));
        Assert.Equal("Jogo na frente → perfil Jogar", vm.Rules[0].Name);

        vm.Enabled = true;
        Assert.False(engine.Enabled);
        Assert.StartsWith("Ligada, mas parada", vm.StateText);
        tray = true; vm.Apply();
        Assert.True(engine.Enabled);

        vm.NewTriggerKind = (int)TriggerKind.AppStarted; vm.NewTrigger = "Spotify"; vm.NewActionKind = (int)ActionKind.AppVolume; vm.NewTarget = "Spotify"; vm.NewValue = 30;
        Assert.True(vm.AddRule());
        Assert.Equal(4, vm.Rules.Count);
        Assert.Contains("Spotify em 30%", vm.Rules[3].Summary);
        Assert.Contains("Spotify", settings.Values[AutomationStore.RulesKey]);
        var reloaded = new AutomationViewModel(engine, settings, new TextCatalog("pt-BR"), () => tray);
        Assert.Equal(4, reloaded.Rules.Count);
        Assert.True(reloaded.Enabled);
    }
}
