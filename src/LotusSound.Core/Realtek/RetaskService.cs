using System.Text.Json;
using LotusSound.Core.Audio;
using LotusSound.Core.Domain;
using LotusSound.Core.Journal;

namespace LotusSound.Core.Realtek;

public sealed record RetaskTiming(TimeSpan Poll, TimeSpan MaxWait)
{
    public static readonly RetaskTiming Default = new(TimeSpan.FromMilliseconds(500), TimeSpan.FromSeconds(6));
}

public enum LearnStep { Speakers, Headphones }

public enum SwitchStatus { Done, AlreadyThere, NotLearned, DriverChanged, TooSoon, ConsoleProblem, RevertedAfterFailure, Failed }

public sealed record SwitchResult(SwitchStatus Status, CheckResult Check, OutputTarget? Now, ConsoleProblem Console = ConsoleProblem.None);

public sealed record LearnResult(bool Saved, string? ProblemKey, int ChangedLists);

/// <summary>
/// "Ensinar e repetir" (ADR-003, revised in M4): the user switches once in the Realtek Audio Console while Lotus Sound reads it;
/// afterwards Lotus Sound makes the same choice in the console by UI Automation and checks the jacks Windows reports.
/// A failed check is put back automatically. One switch every 5 s at most. Nothing is written to the registry.
/// </summary>
public sealed partial class RetaskService(IRealtekDeviceReader devices, IRealtekConsole console, ILearnedRetaskStore store,
    IAudioEndpointReader audio, OperationJournal journal, TimeProvider clock, RetaskTiming? timing = null)
{
    public const string Module = "connections";
    public const string Kind = "realtek-console-retask";
    private readonly RetaskTiming timing = timing ?? RetaskTiming.Default;
    private readonly SwitchRateLimit rate = new(clock);
    private (ConsoleState Console, AudioSnapshot Audio, RealtekDevice Device)? speakersCapture;

    public LearnedRetask? Learned => store.Load();
    public bool ConsoleInstalled => console.IsInstalled;
    public bool OpenConsole() => console.TryOpen();

    public async Task<RealtekDevice?> FindDeviceAsync(CancellationToken cancellation) => FindDevice(await ReadAudioAsync(cancellation));

    /// <summary>Step 1: the console shows "caixa". Step 2: the user switched it to "fone"; the difference is saved.</summary>
    public async Task<LearnResult> CaptureAsync(LearnStep step, CancellationToken cancellation)
    {
        var snapshot = await ReadAudioAsync(cancellation);
        var device = FindDevice(snapshot);
        if (device is null) return new(false, "Retask_Problem_NoRealtek", 0);
        var read = await console.ReadOpenPageAsync(cancellation);
        if (read.State is not { } state) return new(false, $"Retask_Problem_Console_{read.Problem}", 0);
        if (step == LearnStep.Speakers)
        {
            speakersCapture = (state, snapshot, device);
            return new(false, null, 0);
        }
        if (speakersCapture is not { } first) return new(false, "Retask_Problem_StepOrder", 0);
        if (first.Device != device) return new(false, "Retask_Problem_DriverChanged", 0);
        if (first.Console.PageId != state.PageId || first.Console.Options.Count != state.Options.Count) return new(false, "Retask_Problem_PageChanged", 0);

        // Every list that has an option, from each state: the console may move another jack by itself (it did on the reference PC).
        var changed = Enumerable.Range(0, state.Options.Count).Count(i => first.Console.Options[i] != state.Options[i]);
        if (changed == 0) return new(false, "Retask_Problem_NothingChanged", 0);
        var endpointId = ChangedEndpoint(first.Audio, snapshot);
        if (endpointId is null) return new(false, "Retask_Problem_NoSignature", changed);
        static List<ConsoleChoice> Choices(ConsoleState s) =>
            s.Options.Select((o, i) => (o, i)).Where(x => x.o is not null).Select(x => new ConsoleChoice(x.i, x.o!)).ToList();

        store.Save(new LearnedRetask(device, state.PageId, state.Options.Count, Choices(first.Console), Choices(state),
            JackSignature.From(first.Audio, endpointId)!, JackSignature.From(snapshot, endpointId)!, clock.GetUtcNow()));
        speakersCapture = null;
        return new(true, null, changed);
    }

    public void Forget() { store.Clear(); speakersCapture = null; }

    public async Task<OutputTarget?> CurrentAsync(CancellationToken cancellation) =>
        store.Load() is { } learned ? learned.Current(await ReadAudioAsync(cancellation)) : null;

    public async Task<SwitchResult> SwitchAsync(OutputTarget target, CancellationToken cancellation)
    {
        if (store.Load() is not { } learned) return new(SwitchStatus.NotLearned, CheckResult.NotVerified("not-learned"), null);
        var before = await ReadAudioAsync(cancellation);
        var now = learned.Current(before);
        if (now == target) return new(SwitchStatus.AlreadyThere, CheckResult.Ok("already"), now);
        if (FindDevice(before) != learned.Device) return new(SwitchStatus.DriverChanged, CheckResult.NotVerified("driver-changed"), now);
        if (!rate.TryEnter()) return new(SwitchStatus.TooSoon, CheckResult.NotVerified("rate-limit"), now);

        var back = now is { } previous ? learned.ChoicesFor(previous) : null;
        var op = journal.Begin(new OperationDraft(Module, Kind, target.ToString(),
            Json(new { now = now?.ToString(), choices = back, jacks = JackSignature.From(before, learned.Speakers.EndpointId) })));

        var problem = await console.ApplyAsync(learned.PageId, learned.ChoicesFor(target), cancellation);
        if (problem != ConsoleProblem.None)
        {
            journal.MarkFailed(op.Id, $"console-{problem}");
            var after = await CurrentSafeAsync(learned, CancellationToken.None);
            return new(SwitchStatus.ConsoleProblem, CheckResult.Failure($"console-{problem}"), after, problem);
        }
        journal.MarkApplied(op.Id, Json(new { choices = learned.ChoicesFor(target) }));

        var settled = await WaitForAsync(learned, target, cancellation);
        var signature = JackSignature.From(settled, learned.Speakers.EndpointId);
        if (learned.SignatureFor(target).SameAs(signature))
        {
            journal.RecordVerification(op.Id, CheckResult.Ok("jacks-match"), Json(new { jacks = signature }));
            return new(SwitchStatus.Done, CheckResult.Ok("jacks-match"), target);
        }

        // The jacks did not move as learned: make the previous choice again (automatic revert, master prompt 7.2).
        journal.RecordVerification(op.Id, CheckResult.Failure("jacks-did-not-change"), Json(new { jacks = signature }));
        if (back is null) return new(SwitchStatus.Failed, CheckResult.Failure("jacks-did-not-change"), learned.Current(settled));
        var undo = await console.ApplyAsync(learned.PageId, back, CancellationToken.None);
        var restored = learned.Current(await WaitForAsync(learned, now!.Value, CancellationToken.None));
        if (undo == ConsoleProblem.None && restored == now)
        {
            journal.MarkReverted(op.Id, Json(new { jacks = signature, revert = "automatic" }));
            return new(SwitchStatus.RevertedAfterFailure, CheckResult.Failure("jacks-did-not-change"), restored);
        }
        return new(SwitchStatus.Failed, CheckResult.Failure("revert-failed"), restored);
    }

    private async Task<AudioSnapshot> WaitForAsync(LearnedRetask learned, OutputTarget target, CancellationToken cancellation)
    {
        var started = clock.GetUtcNow();
        while (true)
        {
            AudioSnapshot snapshot;
            try { snapshot = await ReadAudioAsync(cancellation); }
            catch (Exception) when (clock.GetUtcNow() - started < timing.MaxWait) { await Task.Delay(timing.Poll, cancellation); continue; }
            if (learned.Current(snapshot) == target || clock.GetUtcNow() - started >= timing.MaxWait) return snapshot;
            await Task.Delay(timing.Poll, cancellation);
        }
    }

    private async Task<OutputTarget?> CurrentSafeAsync(LearnedRetask learned, CancellationToken cancellation)
    {
        try { return learned.Current(await ReadAudioAsync(cancellation)); } catch (Exception) { return null; }
    }

    private async Task<AudioSnapshot> ReadAudioAsync(CancellationToken cancellation) =>
        AudioInterpreter.Interpret(await audio.ReadAsync(cancellation), clock.GetUtcNow());

    private RealtekDevice? FindDevice(AudioSnapshot snapshot)
    {
        var endpoint = snapshot.Endpoints.FirstOrDefault(e => e.IsRealtek && e.IsDefault) ?? snapshot.Endpoints.FirstOrDefault(e => e.IsRealtek);
        return endpoint is null ? null : devices.Find(endpoint.AdapterDeviceId);
    }

    /// <summary>The Realtek output whose jack list differs between the two captures: that is how a switch is verified.</summary>
    private static string? ChangedEndpoint(AudioSnapshot speakers, AudioSnapshot headphones) =>
        speakers.Endpoints.Where(e => e.IsRealtek && e.JacksAvailable).Select(e => e.Id)
            .FirstOrDefault(id => JackSignature.From(speakers, id) is { } a && JackSignature.From(headphones, id) is { } b && !a.SameAs(b));

    private static string Json(object value) => JsonSerializer.Serialize(value);
}
