using LotusSound.Core.Audio;
using LotusSound.Core.Domain;
using LotusSound.Core.Journal;
using LotusSound.Core.QuickSwitch;
using LotusSound.Core.Realtek;

namespace LotusSound.Tests;

public class QuickSwitchTests
{
    private const string Speakers = "{0.0.0.00000000}.{speakers}", Monitor = "{0.0.0.00000000}.{hdmi}", Usb = "{0.0.0.00000000}.{usb}";

    /// <summary>Windows as the switch sees it: a default device that the setter moves, unless told to ignore the call.</summary>
    private sealed class FakeWindows : IAudioEndpointReader, IDefaultOutputSetter, IConfirmationSound,
        IRealtekConsole, IRealtekDeviceReader, ILearnedRetaskStore
    {
        public string Default = Speakers;
        public bool Ignore, Available = true;
        public int Sets, Beeps;
        public bool IsAvailable => Available;
        public Task<RawSnapshot> ReadAsync(CancellationToken c) => Task.FromResult(new RawSnapshot(
            [Endpoint(Speakers, "Alto-falantes (Realtek(R) Audio)"), Endpoint(Monitor, "Monitor (NVIDIA)"), Endpoint(Usb, "Headset USB", state: 4)], Default, Default));
        public Task<bool> SetDefaultAsync(string id, CancellationToken c) { Sets++; if (!Ignore) Default = id; return Task.FromResult(true); }
        public void Play() => Beeps++;
        // No Realtek lesson here: the Realtek half is covered by RealtekTests.
        public bool IsInstalled => false;
        public bool TryOpen() => false;
        public bool IsOpen => false;
        public void Close() { }
        public Task<(ConsolePage? Page, ConsoleProblem Problem)> ReadJackPageAsync(CancellationToken c) => Task.FromResult<(ConsolePage?, ConsoleProblem)>((null, ConsoleProblem.NotInstalled));
        public Task<ConsoleRead> ReadOpenPageAsync(CancellationToken c) => Task.FromResult(new ConsoleRead(null, ConsoleProblem.NotInstalled));
        public Task<ConsoleProblem> ApplyAsync(string p, IReadOnlyList<ConsoleChoice> ch, CancellationToken c) => Task.FromResult(ConsoleProblem.NotInstalled);
        public RealtekDevice? Find(string? a) => null;
        public LearnedRetask? Load() => null;
        public void Save(LearnedRetask l) { }
        public void Clear() { }
        private static RawEndpoint Endpoint(string id, string name, uint state = 1) => new(id, name, null, null, state, null, null, null);
    }

    private static (QuickSwitchService Quick, FakeWindows Windows, MemoryStore Ops) Make()
    {
        var w = new FakeWindows(); var ops = new MemoryStore(); var clock = new FakeClock(DateTimeOffset.UnixEpoch);
        var journal = new OperationJournal(ops, clock);
        var retask = new RetaskService(w, w, w, w, journal, clock);
        return (new QuickSwitchService(w, w, retask, w, journal, clock), w, ops);
    }

    [Fact]
    public async Task Lists_only_active_outputs_and_marks_the_current_one()
    {
        var (quick, _, _) = Make();
        var targets = await quick.TargetsAsync(default);
        Assert.Equal([Speakers, Monitor], targets.Select(t => t.EndpointId)); // the unplugged USB headset is left out
        Assert.True(targets[0].IsCurrent);
        Assert.Equal(Monitor, QuickSwitchService.Next(targets)!.EndpointId);
    }

    [Fact]
    public void Hotkey_prefers_the_learned_speakers_and_headphones_pair()
    {
        List<SwitchTarget> targets =
        [
            new("realtek:Speakers", "Realtek", Speakers, OutputTarget.Speakers, true),
            new("realtek:Headphones", "Realtek", Speakers, OutputTarget.Headphones, false),
            new("device:" + Monitor, "Monitor", Monitor, null, false),
        ];
        Assert.Equal(OutputTarget.Headphones, QuickSwitchService.Next(targets)!.Realtek);
        targets[0] = targets[0] with { IsCurrent = false }; targets[1] = targets[1] with { IsCurrent = true };
        Assert.Equal(OutputTarget.Speakers, QuickSwitchService.Next(targets)!.Realtek); // never jumps to the monitor
        Assert.Null(QuickSwitchService.Next([targets[2]]));
    }

    [Fact]
    public async Task A_switch_is_ok_only_after_reading_the_new_default_back()
    {
        var (quick, w, ops) = Make();
        var r = await quick.ToggleAsync(default);
        Assert.Equal(QuickSwitchStatus.Done, r.Status);
        Assert.Equal(Monitor, w.Default);
        Assert.Equal(1, w.Beeps);
        Assert.Equal(OperationStatus.Verified, ops.List(10).Single().Status);
        Assert.Equal(QuickSwitchStatus.AlreadyThere, (await quick.SwitchAsync((await quick.TargetsAsync(default))[1], default)).Status);
        Assert.Equal(1, w.Beeps);
    }

    [Fact]
    public async Task Windows_ignoring_the_switch_is_a_failure_and_nothing_is_left_half_done()
    {
        var (quick, w, ops) = Make();
        w.Ignore = true;
        var r = await quick.ToggleAsync(default);
        Assert.Equal(CheckState.Failure, r.Check.State);
        Assert.Equal(Speakers, w.Default);
        Assert.Equal(0, w.Beeps);
        Assert.Contains(ops.List(10).Single().Status, new[] { OperationStatus.Reverted, OperationStatus.Failed });
    }

    [Fact]
    public async Task Missing_interface_is_not_verified_and_changes_nothing()
    {
        var (quick, w, ops) = Make();
        w.Available = false;
        var r = await quick.ToggleAsync(default);
        Assert.Equal(QuickSwitchStatus.Unavailable, r.Status);
        Assert.Equal(CheckState.NotVerified, r.Check.State);
        Assert.Equal(0, w.Sets);
        Assert.Empty(ops.List(10));
    }
}
