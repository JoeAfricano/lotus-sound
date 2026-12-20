using LotusSound.Core.Abstractions;
using LotusSound.Core.Audio;
using LotusSound.Core.Journal;
using LotusSound.Core.QuickSwitch;
using LotusSound.Core.Realtek;

namespace LotusSound.Tests;

public class OutputLockTests
{
    /// <summary>A tiny Windows: two outputs (speakers and an HDMI monitor) and a default that the setter or "Windows" can move.</summary>
    private sealed class World : IAudioEndpointReader, IDefaultOutputSetter, IAudioChangeSource, IConfirmationSound, ISettingsStore,
        IRealtekConsole, IRealtekDeviceReader, ILearnedRetaskStore
    {
        public string Default = "spk";
        public uint SpeakersState = 1;
        public int Sets;
        public readonly Dictionary<string, string> Values = [];
        public Task<RawSnapshot> ReadAsync(CancellationToken c) => Task.FromResult(new RawSnapshot(
        [
            new RawEndpoint("spk", "Alto-falantes", "Realtek", null, SpeakersState, 1, null, null),
            new RawEndpoint("hdmi", "Monitor HDMI", "NVIDIA", null, 1, 1, null, null),
        ], Default, Default));
        public bool IsAvailable => true;
        public Task<bool> SetDefaultAsync(string id, CancellationToken c) { Sets++; Default = id; return Task.FromResult(true); }
        public event EventHandler? Changed { add { } remove { } }
        public void Start() { }
        public void Stop() { }
        public void Play() { }
        public string? Get(string key) => Values.GetValueOrDefault(key);
        public void Set(string key, string value) => Values[key] = value;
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
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 12, 19, 20, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static (OutputLockService Lock, QuickSwitchService Quick, World World, Clock Clock, MemoryStore Ops) Make()
    {
        var w = new World(); var clock = new Clock(); var ops = new MemoryStore();
        var journal = new OperationJournal(ops, clock);
        var quick = new QuickSwitchService(w, w, new RetaskService(w, w, w, w, journal, clock), w, journal, clock) { PlaySound = false };
        return (new OutputLockService(w, w, w, w, journal, clock, quick), quick, w, clock, ops);
    }

    [Fact]
    public async Task Off_by_default_and_never_touches_the_default()
    {
        var (outputLock, _, w, _, _) = Make();
        w.Default = "hdmi";
        Assert.False(outputLock.IsEnabled);
        Assert.Equal(LockOutcome.Off, await outputLock.CheckAsync(CancellationToken.None));
        Assert.Equal(0, w.Sets);
    }

    [Fact]
    public async Task Goes_back_when_Windows_moves_the_default_and_counts_it()
    {
        var (outputLock, _, w, _, _) = Make();
        Assert.True(await outputLock.SetEnabledAsync(true, CancellationToken.None));
        Assert.Equal("spk", outputLock.LockedId);
        Assert.Equal(LockOutcome.Kept, await outputLock.CheckAsync(CancellationToken.None));

        w.Default = "hdmi"; // the monitor turned on and Windows moved the sound there
        Assert.Equal(LockOutcome.Restored, await outputLock.CheckAsync(CancellationToken.None));
        Assert.Equal("spk", w.Default);
        Assert.Equal(1, outputLock.Count);
    }

    [Fact]
    public async Task Never_fights_for_an_unplugged_device_and_gives_up_after_three_returns_in_a_minute()
    {
        var (outputLock, _, w, clock, _) = Make();
        await outputLock.SetEnabledAsync(true, CancellationToken.None);
        w.SpeakersState = 8; w.Default = "hdmi"; // speakers unplugged
        Assert.Equal(LockOutcome.NotPresent, await outputLock.CheckAsync(CancellationToken.None));
        Assert.Equal(0, w.Sets);

        w.SpeakersState = 1;
        for (var i = 0; i < 3; i++)
        {
            w.Default = "hdmi"; clock.Now = clock.Now.AddSeconds(5);
            Assert.Equal(LockOutcome.Restored, await outputLock.CheckAsync(CancellationToken.None));
        }
        w.Default = "hdmi";
        Assert.Equal(LockOutcome.GaveUp, await outputLock.CheckAsync(CancellationToken.None));
        Assert.Equal("hdmi", w.Default); // left alone
        Assert.True(outputLock.GaveUp);
        await outputLock.SetEnabledAsync(true, CancellationToken.None); // turning it on again resumes, locked on what plays now
        Assert.False(outputLock.GaveUp);
        Assert.Equal("hdmi", outputLock.LockedId);
    }

    [Fact]
    public async Task A_switch_the_user_asks_for_becomes_the_locked_device()
    {
        var (outputLock, quick, w, _, _) = Make();
        await outputLock.SetEnabledAsync(true, CancellationToken.None);
        var hdmi = (await quick.TargetsAsync(CancellationToken.None)).Single(t => t.EndpointId == "hdmi");
        await quick.SwitchAsync(hdmi, CancellationToken.None);
        Assert.Equal("hdmi", outputLock.LockedId);
        Assert.Equal(LockOutcome.Kept, await outputLock.CheckAsync(CancellationToken.None));
        Assert.Equal("hdmi", w.Default);
    }
}
