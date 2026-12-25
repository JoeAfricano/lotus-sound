using System.Text.Json;
using LotusSound.Core.Audio;
using LotusSound.Core.Domain;
using LotusSound.Core.Journal;
using LotusSound.Core.Realtek;

namespace LotusSound.Core.QuickSwitch;

/// <summary>Sets the Windows default playback device (IPolicyConfig, ADR-002). The only class that may call it lives in Infrastructure.</summary>
public interface IDefaultOutputSetter
{
    /// <summary>False when the interface is missing on this Windows build ("NÃO VERIFICADO", never a crash).</summary>
    bool IsAvailable { get; }
    Task<bool> SetDefaultAsync(string endpointId, CancellationToken cancellation);
}

/// <summary>Short confirmation sound on the new device (master prompt 7.3), on by default, only after a verified switch.</summary>
public interface IConfirmationSound
{
    void Play();
}

/// <summary>Something the quick switch can go to: a Windows device, or a learned Realtek jack state (master prompt 7.3).</summary>
public sealed record SwitchTarget(string Key, string Name, string EndpointId, OutputTarget? Realtek, bool IsCurrent);

public enum QuickSwitchStatus { Done, AlreadyThere, NoTargets, Unavailable, Failed, RevertedAfterFailure, RealtekProblem }

public sealed record QuickSwitchResult(QuickSwitchStatus Status, CheckResult Check, SwitchTarget? Target, SwitchResult? Realtek = null);

/// <summary>
/// Quick switch for the tray and the hotkey (M5). Every switch is a journaled change, read back from Windows before it is
/// called done; a device that did not become the default is put back. Nothing runs between switches.
/// </summary>
public sealed class QuickSwitchService(IAudioEndpointReader audio, IDefaultOutputSetter setter, RetaskService retask, IConfirmationSound sound,
    OperationJournal journal, TimeProvider clock)
{
    public const string Module = "quick-switch";
    public const string Kind = "default-output";
    public bool PlaySound { get; set; } = true;

    /// <summary>After a switch the user asked for ended on the target (done or already there).</summary>
    public event EventHandler<SwitchTarget>? Switched;

    public async Task<IReadOnlyList<SwitchTarget>> TargetsAsync(CancellationToken cancellation)
    {
        var snapshot = await ReadAsync(cancellation);
        return Targets(snapshot, retask.Learned);
    }

    /// <summary>
    /// Learned Realtek states first (Caixa, Fone), then every other active output. The learned endpoint is not listed on its
    /// own: its two states already are.
    /// </summary>
    public static IReadOnlyList<SwitchTarget> Targets(AudioSnapshot snapshot, LearnedRetask? learned)
    {
        var list = new List<SwitchTarget>();
        var learnedId = learned?.Speakers.EndpointId;
        if (learned is not null && snapshot.Endpoints.FirstOrDefault(e => e.Id == learnedId && e.State == EndpointState.Active) is { } realtek)
        {
            var now = realtek.IsDefault ? learned.Current(snapshot) : null;
            list.Add(new("realtek:Speakers", realtek.Name, realtek.Id, OutputTarget.Speakers, now == OutputTarget.Speakers));
            list.Add(new("realtek:Headphones", realtek.Name, realtek.Id, OutputTarget.Headphones, now == OutputTarget.Headphones));
        }
        foreach (var e in snapshot.Endpoints.Where(e => e.State == EndpointState.Active && e.Id != learnedId))
            list.Add(new("device:" + e.Id, e.Name, e.Id, null, e.IsDefault));
        return list;
    }

    /// <summary>
    /// The hotkey: with a learned Realtek, Caixa ⇄ Fone (the switch this app exists for); otherwise the next active output.
    /// </summary>
    public static SwitchTarget? Next(IReadOnlyList<SwitchTarget> targets)
    {
        var realtek = targets.Where(t => t.Realtek is not null).ToList();
        var ring = realtek.Count == 2 ? realtek : targets.ToList();
        if (ring.Count < 2) return null;
        var i = ring.FindIndex(t => t.IsCurrent);
        return ring[(i + 1) % ring.Count];
    }

    public async Task<QuickSwitchResult> ToggleAsync(CancellationToken cancellation)
    {
        var next = Next(await TargetsAsync(cancellation));
        return next is null ? new(QuickSwitchStatus.NoTargets, CheckResult.NotVerified("fewer-than-two-targets"), null)
            : await SwitchAsync(next, cancellation);
    }

    public async Task<QuickSwitchResult> SwitchAsync(SwitchTarget target, CancellationToken cancellation)
    {
        var result = await SwitchCoreAsync(target, cancellation);
        if (result.Status is QuickSwitchStatus.Done or QuickSwitchStatus.AlreadyThere) Switched?.Invoke(this, target);
        return result;
    }

    private async Task<QuickSwitchResult> SwitchCoreAsync(SwitchTarget target, CancellationToken cancellation)
    {
        var before = await ReadAsync(cancellation);
        var previous = before.Default?.Id;
        if (previous != target.EndpointId)
        {
            if (!setter.IsAvailable) return new(QuickSwitchStatus.Unavailable, CheckResult.NotVerified("policy-config-missing"), target);
            var op = journal.Begin(new OperationDraft(Module, Kind, target.EndpointId, Json(new { defaultId = previous })));
            var set = await TrySetAsync(target.EndpointId, cancellation);
            if (!set) { journal.MarkFailed(op.Id, "set-default-failed"); return new(QuickSwitchStatus.Failed, CheckResult.Failure("set-default-failed"), target); }
            journal.MarkApplied(op.Id, Json(new { defaultId = target.EndpointId }));
            // Read back through the documented API (ADR-002): only that makes it OK.
            var after = await ReadAsync(cancellation);
            if (after.Default?.Id != target.EndpointId)
            {
                journal.RecordVerification(op.Id, CheckResult.Failure("default-did-not-change"), Json(new { defaultId = after.Default?.Id }));
                if (previous is not null && await TrySetAsync(previous, CancellationToken.None)
                    && (await ReadAsync(CancellationToken.None)).Default?.Id == previous)
                {
                    journal.MarkReverted(op.Id);
                    return new(QuickSwitchStatus.RevertedAfterFailure, CheckResult.Failure("default-did-not-change"), target);
                }
                return new(QuickSwitchStatus.Failed, CheckResult.Failure("default-did-not-change"), target);
            }
            journal.RecordVerification(op.Id, CheckResult.Ok("default-read-back"), Json(new { defaultId = target.EndpointId }));
        }

        if (target.Realtek is { } state)
        {
            var r = await retask.SwitchAsync(state, cancellation);
            var ok = r.Status is SwitchStatus.Done or SwitchStatus.AlreadyThere;
            if (!ok) return new(QuickSwitchStatus.RealtekProblem, r.Check, target, r);
            if (r.Status == SwitchStatus.AlreadyThere && previous == target.EndpointId) return new(QuickSwitchStatus.AlreadyThere, CheckResult.Ok("already"), target, r);
        }
        else if (previous == target.EndpointId) return new(QuickSwitchStatus.AlreadyThere, CheckResult.Ok("already"), target);

        if (PlaySound) sound.Play();
        return new(QuickSwitchStatus.Done, CheckResult.Ok("verified"), target);
    }

    /// <summary>A Windows call that hangs (timeout) is a failed switch, never an operation left pending.</summary>
    private async Task<bool> TrySetAsync(string endpointId, CancellationToken cancellation)
    {
        try { return await setter.SetDefaultAsync(endpointId, cancellation); }
        catch (TimeoutException) { return false; }
    }

    private async Task<AudioSnapshot> ReadAsync(CancellationToken cancellation) =>
        AudioInterpreter.Interpret(await audio.ReadAsync(cancellation), clock.GetUtcNow());

    private static string Json(object value) => JsonSerializer.Serialize(value);
}
