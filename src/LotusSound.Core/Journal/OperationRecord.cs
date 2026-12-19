using LotusSound.Core.Domain;

namespace LotusSound.Core.Journal;

public enum OperationStatus { Pending, Applied, Verified, Failed, Reverted }

/// <summary>One row of operation_journal (master prompt section 9). BEFORE/AFTER are kept as JSON.</summary>
public sealed record OperationRecord(
    Guid Id,
    DateTimeOffset CreatedAt,
    string Module,
    string Kind,
    string Target,
    string BeforeJson,
    string? AfterJson,
    OperationStatus Status,
    CheckState? VerificationState,
    string? EvidenceJson,
    DateTimeOffset? RevertedAt,
    string? Error);

/// <summary>What a module wants to change, written as Pending BEFORE anything is applied.</summary>
public sealed record OperationDraft(string Module, string Kind, string Target, string BeforeJson);

/// <summary>Storage only: no rules. SQLite in the app, in-memory in tests.</summary>
public interface IOperationStore
{
    void Insert(OperationRecord record);
    void Update(OperationRecord record);
    OperationRecord? Get(Guid id);
    IReadOnlyList<OperationRecord> List(int limit = 200);
}
