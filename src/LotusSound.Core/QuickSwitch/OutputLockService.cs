using System.Text.Json;
using LotusSound.Core.Abstractions;
using LotusSound.Core.Audio;
using LotusSound.Core.Domain;
using LotusSound.Core.Journal;

namespace LotusSound.Core.QuickSwitch;

public enum LockOutcome { Off, Kept, Restored, NotPresent, Failed, GaveUp }

/// <summary>
/// Travar saída padrão (master prompt 7.3), off by default. When Windows moves the default playback device by itself
/// (e.g. an HDMI monitor turned on), it goes back to the device the user chose and counts how many times that happened.
/// Event driven only (Windows device notifications); nothing is polled. Every return is journaled and read back.
/// It never fights: a locked device that is not plugged in is left alone, and after 3 returns in a minute it stops until
/// the user turns it on again.
/// </summary>
public sealed class OutputLockService
{
    public const string EnabledKey = "lock.enabled", EndpointKey = "lock.endpoint", NameKey = "lock.name", CountKey = "lock.count";
    public const string Module = "output-lock", Kind = "default-output";
    private const int MaxReturns = 3;
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    private readonly IAudioEndpointReader audio;
    private readonly IAudioChangeSource changes;
    private readonly IDefaultOutputSetter setter;
    private readonly ISettingsStore store;
    private readonly OperationJournal journal;
    private readonly TimeProvider clock;
    private readonly Queue<DateTimeOffset> recent = new();
    private readonly SemaphoreSlim gate = new(1, 1);
    private bool listening, gaveUp;

    public OutputLockService(IAudioEndpointReader audio, IAudioChangeSource changes, IDefaultOutputSetter setter, ISettingsStore store,
        OperationJournal journal, TimeProvider clock, QuickSwitchService quick)
    {
        this.audio = audio; this.changes = changes; this.setter = setter; this.store = store; this.journal = journal; this.clock = clock;
        // A switch the user asked for (button, tray, hotkey) becomes the new locked device.
        quick.Switched += (_, target) => { if (IsEnabled) Remember(target.EndpointId, target.Name); };
    }

    /// <summary>Raised after each check, from a worker thread.</summary>
    public event EventHandler<LockOutcome>? Checked;

    public bool IsEnabled => store.Get(EnabledKey) == "1";
    public string? LockedId => store.Get(EndpointKey);
    public string? LockedName => store.Get(NameKey);
    public int Count => int.TryParse(store.Get(CountKey), out var n) ? n : 0;
    public bool GaveUp => gaveUp;

    /// <summary>Turns the lock on for the device that is the default now, or off. Turning it on clears the "gave up" state.</summary>
    public async Task<bool> SetEnabledAsync(bool enabled, CancellationToken cancellation)
    {
        if (!enabled) { store.Set(EnabledKey, "0"); Stop(); return true; }
        var current = (await ReadAsync(cancellation)).Default;
        if (current is null) return false;
        Remember(current.Id, current.Name);
        store.Set(EnabledKey, "1");
        gaveUp = false; recent.Clear();
        Start();
        return true;
    }

    /// <summary>Called once at start: listens only if the user turned the lock on.</summary>
    public void Start()
    {
        if (!IsEnabled || listening) return;
        listening = true;
        changes.Changed += OnChanged;
        changes.Start();
    }

    public void Stop()
    {
        if (!listening) return;
        listening = false;
        changes.Changed -= OnChanged;
        changes.Stop();
    }

    private void Remember(string id, string name) { store.Set(EndpointKey, id); store.Set(NameKey, name); }

    private async void OnChanged(object? sender, EventArgs e)
    {
        try { Checked?.Invoke(this, await CheckAsync(CancellationToken.None)); }
        catch (Exception) { Checked?.Invoke(this, LockOutcome.Failed); }
    }

    /// <summary>One check: if the default moved away from the locked device, put it back and read it back.</summary>
    public async Task<LockOutcome> CheckAsync(CancellationToken cancellation)
    {
        if (!IsEnabled || LockedId is not { } locked) return LockOutcome.Off;
        if (gaveUp) return LockOutcome.GaveUp;
        await gate.WaitAsync(cancellation);
        try
        {
            var snapshot = await ReadAsync(cancellation);
            if (snapshot.Default?.Id == locked) return LockOutcome.Kept;
            var target = snapshot.Endpoints.FirstOrDefault(e => e.Id == locked);
            if (target is null || target.State != EndpointState.Active) return LockOutcome.NotPresent; // unplugged: never fight for it
            var now = clock.GetUtcNow();
            while (recent.Count > 0 && now - recent.Peek() > Window) recent.Dequeue();
            if (recent.Count >= MaxReturns) { gaveUp = true; return LockOutcome.GaveUp; }
            if (!setter.IsAvailable) return LockOutcome.Failed;

            var previous = snapshot.Default?.Id;
            var op = journal.Begin(new OperationDraft(Module, Kind, locked, Json(new { defaultId = previous })));
            bool set;
            try { set = await setter.SetDefaultAsync(locked, cancellation); } catch (TimeoutException) { set = false; }
            if (!set) { journal.MarkFailed(op.Id, "set-default-failed"); return LockOutcome.Failed; }
            journal.MarkApplied(op.Id, Json(new { defaultId = locked }));
            var after = await ReadAsync(cancellation);
            if (after.Default?.Id != locked)
            {
                journal.RecordVerification(op.Id, CheckResult.Failure("default-did-not-change"), Json(new { defaultId = after.Default?.Id }));
                return LockOutcome.Failed;
            }
            journal.RecordVerification(op.Id, CheckResult.Ok("default-read-back"), Json(new { defaultId = locked }));
            recent.Enqueue(now);
            store.Set(CountKey, (Count + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));
            return LockOutcome.Restored;
        }
        finally { gate.Release(); }
    }

    private async Task<AudioSnapshot> ReadAsync(CancellationToken cancellation) =>
        AudioInterpreter.Interpret(await audio.ReadAsync(cancellation), clock.GetUtcNow());

    private static string Json(object value) => JsonSerializer.Serialize(value);
}
