using LotusSound.Core.Abstractions;
using LotusSound.Core.Audio;
using LotusSound.Core.Domain;
using LotusSound.Core.Eq;
using LotusSound.Core.Health;
using LotusSound.Core.Journal;

namespace LotusSound.Tests;

public class DisconnectTests
{
    private sealed class Quiet : IAppLog { public void Info(string m) { } public void Warning(string m, Exception? e = null) { } }
    private sealed class Settings : ISettingsStore { public Dictionary<string, string> V = []; public string? Get(string k) => V.GetValueOrDefault(k); public void Set(string k, string v) => V[k] = v; }
    private sealed class Store : IDisconnectStore { public List<DisconnectEvent> All = []; public void Add(DisconnectEvent e) => All.Add(e); public IReadOnlyList<DisconnectEvent> Since(DateTimeOffset f) => All.Where(e => e.At >= f).ToList(); }
    private sealed class Changes : IAudioChangeSource { public event EventHandler? Changed; public void Start() { } public void Stop() { } public void Raise() => Changed?.Invoke(this, EventArgs.Empty); }
    private sealed class Reader : IAudioEndpointReader { public RawSnapshot Next = Snap(1); public Task<RawSnapshot> ReadAsync(CancellationToken c) => Task.FromResult(Next); }

    // Green rear jack with presence detection: GenLocation 0 = rear, color 0x00FF00.
    private static RawSnapshot Snap(uint state, bool plugged = true) =>
        new([new RawEndpoint("e1", "Alto-falantes", "Realtek", "VEN_10EC", state, 1, [new RawJack(3, 0x00FF00, 1, 1, 0, 0, plugged, 1)], null)], "e1", "e1");

    private static AudioSnapshot A(RawSnapshot r) => AudioInterpreter.Interpret(r, DateTimeOffset.UnixEpoch);

    [Fact]
    public void Only_things_that_were_connected_and_dropped_count()
    {
        Assert.Equal("output", Assert.Single(Disconnects.Diff(A(Snap(1)), A(Snap(8)))).Kind);       // active → unplugged
        Assert.Equal("output", Assert.Single(Disconnects.Diff(A(Snap(1)), A(new RawSnapshot([], null, null)))).Kind); // gone
        Assert.Empty(Disconnects.Diff(A(Snap(2)), A(Snap(8))));                                       // was disabled
        Assert.Empty(Disconnects.Diff(A(Snap(1)), A(Snap(1))));
        Assert.Equal("jack", Assert.Single(Disconnects.Diff(A(Snap(1)), A(Snap(1, plugged: false)))).Kind); // plug pulled out
    }

    [Fact]
    public async Task Watcher_records_drops_but_not_right_after_a_Lotus_Sound_switch()
    {
        var reader = new Reader(); var changes = new Changes(); var store = new Store(); var settings = new Settings(); var ops = new MemoryStore();
        var journal = new OperationJournal(ops, TimeProvider.System);
        var watcher = new DisconnectWatcher(reader, changes, store, settings, journal, new Quiet(), TimeProvider.System);
        await watcher.StartAsync();
        Assert.NotNull(settings.Get(Disconnects.SinceKey));
        reader.Next = Snap(8); await watcher.CheckAsync();
        Assert.Single(store.All);
        reader.Next = Snap(1); await watcher.CheckAsync();
        journal.Begin(new OperationDraft("connections", "realtek-console-retask", "x", "{}"));
        reader.Next = Snap(8); await watcher.CheckAsync();
        Assert.Single(store.All); // ours: not counted
    }

    [Fact]
    public void Health_check_is_not_verified_until_watched_then_warns_when_frequent()
    {
        var now = DateTimeOffset.UtcNow;
        HealthInputs I(DisconnectWatch? d) => new(null, null, false, ApoStatus.Missing, null, [], false, now, d);
        CheckState S(DisconnectWatch? d) => HealthChecks.Run(I(d)).Single(c => c.Key == "disconnects").Result.State;
        Assert.Equal(CheckState.NotVerified, S(null));
        Assert.Equal(CheckState.Ok, S(new(now.AddHours(-2), [])));
        var many = Enumerable.Range(0, 5).Select(i => new DisconnectEvent(now.AddMinutes(-i), "Fone BT", "output")).ToList();
        Assert.Equal(CheckState.Warning, S(new(now.AddHours(-2), many)));
        Assert.Contains("Fone BT ×5", HealthChecks.Run(I(new(now.AddHours(-2), many))).Single(c => c.Key == "disconnects").Evidence);
    }
}
