using System.Text.Json;
using LotusSound.Core.Domain;
using LotusSound.Core.Journal;

namespace LotusSound.Core.Maintenance;

/// <summary>One thing "Restaurar tudo" puts back. Run returns the verified state; an exception becomes FAILURE.</summary>
public sealed record RestoreStep(string Key, Func<CancellationToken, Task<CheckResult>> Run);

public sealed record RestoreOutcome(string Key, CheckResult Result);

/// <summary>
/// Restaurar tudo (M11): turns off everything Lotus Sound changes in Windows (lock, start with Windows, automation, ChatMix,
/// our line in Equalizer APO). Each step verifies itself; the whole run goes to the journal with every result.
/// The jack roles in Realtek and the default output stay as the user left them: they are the user's choice, not ours.
/// </summary>
public static class RestoreAll
{
    public const string Module = "restore-all";

    public static async Task<IReadOnlyList<RestoreOutcome>> RunAsync(IReadOnlyList<RestoreStep> steps, OperationJournal journal, CancellationToken cancellation)
    {
        var op = journal.Begin(new OperationDraft(Module, "restore", "all", JsonSerializer.Serialize(steps.Select(s => s.Key))));
        var results = new List<RestoreOutcome>();
        foreach (var step in steps)
        {
            CheckResult result;
            try { result = await step.Run(cancellation); }
            catch (Exception ex) when (ex is not OperationCanceledException) { result = CheckResult.Failure(ex.Message); }
            results.Add(new RestoreOutcome(step.Key, result));
        }
        journal.MarkApplied(op.Id, JsonSerializer.Serialize(results.Select(r => new { r.Key, State = r.Result.State.ToString(), r.Result.Reason })));
        var failed = results.Count(r => r.Result.State == CheckState.Failure);
        journal.RecordVerification(op.Id, failed == 0 ? CheckResult.Ok($"{results.Count} steps") : CheckResult.Failure($"{failed} of {results.Count} failed"), null);
        return results;
    }
}
