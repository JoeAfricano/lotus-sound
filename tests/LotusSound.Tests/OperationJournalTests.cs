using LotusSound.Core.Domain;
using LotusSound.Core.Journal;
using LotusSound.Infrastructure.Data;

namespace LotusSound.Tests;

public class OperationJournalTests
{
    private static readonly OperationDraft Draft = new("connections", "realtek-retask", "HDAUDIO\\FUNC_01&VEN_10EC", "{\"jack\":\"blue\"}");

    public static IEnumerable<object[]> Stores() => [["memory"], ["sqlite"]];

    private static IOperationStore Create(string kind) => kind == "memory" ? new MemoryStore()
        : new SqliteOperationStore(new SqliteDatabase(Path.Combine(Path.GetTempPath(), "lotussound-tests", Guid.NewGuid() + ".db")));

    [Theory, MemberData(nameof(Stores))]
    public void Begin_writes_pending_before_anything_is_applied(string kind)
    {
        var store = Create(kind); var journal = new OperationJournal(store, TimeProvider.System);
        var record = journal.Begin(Draft);
        var saved = store.Get(record.Id)!;
        Assert.Equal(OperationStatus.Pending, saved.Status);
        Assert.Equal(Draft.BeforeJson, saved.BeforeJson);
        Assert.Null(saved.AfterJson);
    }

    [Theory, MemberData(nameof(Stores))]
    public void Only_an_OK_check_makes_a_change_verified(string kind)
    {
        var journal = new OperationJournal(Create(kind), TimeProvider.System);
        var ok = journal.Begin(Draft); journal.MarkApplied(ok.Id, "{}");
        Assert.Equal(OperationStatus.Verified, journal.RecordVerification(ok.Id, CheckResult.Ok(), "{\"match\":true}").Status);

        var unsure = journal.Begin(Draft); journal.MarkApplied(unsure.Id, "{}");
        var stays = journal.RecordVerification(unsure.Id, CheckResult.NotVerified("indisponível"), null);
        Assert.Equal(OperationStatus.Applied, stays.Status);
        Assert.Equal(CheckState.NotVerified, stays.VerificationState);

        var bad = journal.Begin(Draft); journal.MarkApplied(bad.Id, "{}");
        var failed = journal.RecordVerification(bad.Id, CheckResult.Failure("assinatura diferente"), "{}");
        Assert.Equal(OperationStatus.Failed, failed.Status);
        Assert.Equal("assinatura diferente", failed.Error);
    }

    [Theory, MemberData(nameof(Stores))]
    public void Revert_is_recorded_with_time_and_cannot_happen_twice(string kind)
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero));
        var journal = new OperationJournal(Create(kind), clock);
        var r = journal.Begin(Draft); journal.MarkApplied(r.Id, "{}");
        clock.Now = clock.Now.AddMinutes(1);
        var reverted = journal.MarkReverted(r.Id);
        Assert.Equal(OperationStatus.Reverted, reverted.Status);
        Assert.Equal(clock.Now, reverted.RevertedAt);
        Assert.Throws<InvalidOperationException>(() => journal.MarkReverted(r.Id));
    }

    [Fact]
    public void Cannot_verify_before_applying() =>
        Assert.Throws<InvalidOperationException>(() =>
        {
            var journal = new OperationJournal(new MemoryStore(), TimeProvider.System);
            journal.RecordVerification(journal.Begin(Draft).Id, CheckResult.Ok(), null);
        });

    [Theory, MemberData(nameof(Stores))]
    public void Pending_left_by_a_previous_run_is_found_on_start(string kind)
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero));
        var journal = new OperationJournal(Create(kind), clock);
        var crashed = journal.Begin(Draft);
        var finished = journal.Begin(Draft); journal.MarkApplied(finished.Id, "{}");
        var start = clock.Now.AddSeconds(5);
        clock.Now = start.AddSeconds(1);
        journal.Begin(Draft); // started in this run: not interrupted
        var interrupted = journal.FindInterrupted(start);
        Assert.Equal([crashed.Id], interrupted.Select(r => r.Id));
    }

    [Fact]
    public void A_reason_is_required_for_anything_but_OK()
    {
        Assert.Throws<ArgumentException>(() => CheckResult.NotVerified(" "));
        Assert.Throws<ArgumentException>(() => CheckResult.Warning(""));
        Assert.Equal(CheckState.Ok, CheckResult.Ok().State);
    }
}
