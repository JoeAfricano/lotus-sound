using LotusSound.Core.Abstractions;
using LotusSound.Core.Audio;
using LotusSound.Core.Journal;

namespace LotusSound.Core.Health;

/// <summary>Something that was connected and dropped: an output that went unplugged or away, or a jack that lost its plug.</summary>
public sealed record DisconnectEvent(DateTimeOffset At, string Device, string Kind);

/// <summary>What the Saúde check needs: since when the watch runs and what dropped in the last 24 hours.</summary>
public sealed record DisconnectWatch(DateTimeOffset Since, IReadOnlyList<DisconnectEvent> Last24h);

public interface IDisconnectStore
{
    void Add(DisconnectEvent e);
    IReadOnlyList<DisconnectEvent> Since(DateTimeOffset from);
}

public static class Disconnects
{
    public const string SinceKey = "health.disconnects.since";
    public const int Frequent = 5;

    /// <summary>Drops between two readings. Only things that were really connected count; disabled devices and jacks without presence detection never do.</summary>
    public static IReadOnlyList<(string Device, string Kind)> Diff(AudioSnapshot before, AudioSnapshot after)
    {
        var found = new List<(string, string)>();
        var now = after.Endpoints.ToDictionary(e => e.Id);
        foreach (var old in before.Endpoints.Where(e => e.State == EndpointState.Active))
        {
            if (!now.TryGetValue(old.Id, out var current) || current.State is EndpointState.Unplugged or EndpointState.NotPresent)
            {
                found.Add((old.Name, "output"));
                continue;
            }
            foreach (var jack in old.Jacks.Where(j => j.HasPresenceDetection && j.Plug == PlugState.Plugged))
                if (current.Jacks.FirstOrDefault(j => j.ColorHex == jack.ColorHex && j.Location == jack.Location) is { Plug: PlugState.Empty })
                    found.Add(($"{old.Name} · {jack.Location} {jack.ColorHex}", "jack"));
        }
        return found;
    }
}

/// <summary>
/// Saúde, "desconexões frequentes": counts drops while Lotus Sound runs (window or tray), by Windows events only, no polling.
/// Drops within 15 s of a switch made by Lotus Sound (the Realtek jacks change on purpose) are not counted.
/// </summary>
public sealed class DisconnectWatcher(IAudioEndpointReader reader, IAudioChangeSource changes, IDisconnectStore store, ISettingsStore settings,
    OperationJournal journal, IAppLog log, TimeProvider clock)
{
    private static readonly string[] OwnModules = ["connections", "quick-switch", "output-lock"];
    private readonly SemaphoreSlim gate = new(1, 1);
    private AudioSnapshot? last;
    private bool running;

    public async Task StartAsync()
    {
        if (running) return;
        running = true;
        if (!DateTimeOffset.TryParse(settings.Get(Disconnects.SinceKey), out _)) settings.Set(Disconnects.SinceKey, clock.GetUtcNow().ToString("O"));
        try { last = await ReadAsync(); } catch (Exception ex) { log.Warning("Disconnect watch: first reading failed", ex); }
        changes.Changed += OnChanged;
        changes.Start();
    }

    public void Stop()
    {
        if (!running) return;
        running = false;
        changes.Changed -= OnChanged;
        changes.Stop();
    }

    private async void OnChanged(object? sender, EventArgs e)
    {
        try { await CheckAsync(); }
        catch (Exception ex) { log.Warning("Disconnect watch failed", ex); }
    }

    public async Task CheckAsync()
    {
        await gate.WaitAsync();
        try
        {
            var current = await ReadAsync();
            if (last is not null)
            {
                var drops = Disconnects.Diff(last, current);
                var now = clock.GetUtcNow();
                var ours = journal.History(10).Any(r => OwnModules.Contains(r.Module) && now - r.CreatedAt < TimeSpan.FromSeconds(15));
                if (drops.Count > 0 && ours) log.Info($"Disconnect watch: {drops.Count} change(s) right after a Lotus Sound switch, not counted");
                else foreach (var (device, kind) in drops) store.Add(new DisconnectEvent(now, device, kind));
            }
            last = current;
        }
        finally { gate.Release(); }
    }

    public static DisconnectWatch? Read(ISettingsStore settings, IDisconnectStore store, DateTimeOffset now) =>
        DateTimeOffset.TryParse(settings.Get(Disconnects.SinceKey), out var since) ? new DisconnectWatch(since, store.Since(now.AddHours(-24))) : null;

    private async Task<AudioSnapshot> ReadAsync() => AudioInterpreter.Interpret(await reader.ReadAsync(CancellationToken.None), clock.GetUtcNow());
}
