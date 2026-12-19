using LotusSound.Core.Domain;

namespace LotusSound.Core.Journal;

/// <summary>
/// The Detect → Apply → Confirm → Revert life of every change. Rules live here (testable without Windows):
/// Pending is written before applying; "Verified" only exists with an OK verification; a failed check becomes Failed;
/// Warning/NotVerified keep the change Applied with the state recorded, never shown as success.
/// </summary>
public sealed class OperationJournal(IOperationStore store, TimeProvider clock)
{
    public OperationRecord Begin(OperationDraft draft)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(draft.Module);
        ArgumentException.ThrowIfNullOrWhiteSpace(draft.Kind);
        ArgumentException.ThrowIfNullOrWhiteSpace(draft.Target);
        var record = new OperationRecord(Guid.NewGuid(), clock.GetUtcNow(), draft.Module, draft.Kind, draft.Target,
            draft.BeforeJson, null, OperationStatus.Pending, null, null, null, null);
        store.Insert(record);
        return record;
    }

    public OperationRecord MarkApplied(Guid id, string afterJson) =>
        Move(id, OperationStatus.Applied, r => r with { Status = OperationStatus.Applied, AfterJson = afterJson });

    public OperationRecord RecordVerification(Guid id, CheckResult result, string? evidenceJson)
    {
        var next = result.State switch
        {
            CheckState.Ok => OperationStatus.Verified,
            CheckState.Failure => OperationStatus.Failed,
            _ => OperationStatus.Applied
        };
        var current = Require(id);
        if (current.Status != OperationStatus.Applied) throw new InvalidOperationException($"Only an applied change can be verified (now {current.Status}).");
        var updated = current with
        {
            Status = next,
            VerificationState = result.State,
            EvidenceJson = evidenceJson,
            Error = result.State == CheckState.Failure ? result.Reason : current.Error
        };
        store.Update(updated);
        return updated;
    }

    public OperationRecord MarkFailed(Guid id, string error) =>
        Move(id, OperationStatus.Failed, r => r with { Status = OperationStatus.Failed, Error = error });

    public OperationRecord MarkReverted(Guid id, string? evidenceJson = null) =>
        Move(id, OperationStatus.Reverted, r => r with
        {
            Status = OperationStatus.Reverted,
            RevertedAt = clock.GetUtcNow(),
            EvidenceJson = evidenceJson ?? r.EvidenceJson
        });

    /// <summary>Pending entries older than this run: the app stopped in the middle of a change.</summary>
    public IReadOnlyList<OperationRecord> FindInterrupted(DateTimeOffset processStart) =>
        store.List(int.MaxValue).Where(r => r.Status == OperationStatus.Pending && r.CreatedAt < processStart).ToList();

    public IReadOnlyList<OperationRecord> History(int limit = 200) => store.List(limit);

    public static bool CanMove(OperationStatus from, OperationStatus to) => (from, to) switch
    {
        (OperationStatus.Pending, OperationStatus.Applied or OperationStatus.Failed or OperationStatus.Reverted) => true,
        (OperationStatus.Applied, OperationStatus.Verified or OperationStatus.Failed or OperationStatus.Reverted) => true,
        (OperationStatus.Verified or OperationStatus.Failed, OperationStatus.Reverted) => true,
        _ => false
    };

    private OperationRecord Move(Guid id, OperationStatus to, Func<OperationRecord, OperationRecord> change)
    {
        var current = Require(id);
        if (!CanMove(current.Status, to)) throw new InvalidOperationException($"Cannot move an operation from {current.Status} to {to}.");
        var updated = change(current);
        store.Update(updated);
        return updated;
    }

    private OperationRecord Require(Guid id) => store.Get(id) ?? throw new KeyNotFoundException($"Operation {id} not found.");
}
