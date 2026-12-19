using LotusSound.Core.Journal;

namespace LotusSound.Tests;

internal sealed class MemoryStore : IOperationStore
{
    private readonly List<OperationRecord> items = [];
    public void Insert(OperationRecord record) => items.Add(record);
    public void Update(OperationRecord record) => items[items.FindIndex(r => r.Id == record.Id)] = record;
    public OperationRecord? Get(Guid id) => items.FirstOrDefault(r => r.Id == id);
    public IReadOnlyList<OperationRecord> List(int limit = 200) => items.OrderByDescending(r => r.CreatedAt).Take(limit).ToList();
}

internal sealed class FakeClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;
    public override DateTimeOffset GetUtcNow() => Now;
}
