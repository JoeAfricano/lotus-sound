using System.Collections.Concurrent;
using LotusSound.Core.Journal;
using LotusSound.Core.Realtek;
using LotusSound.Infrastructure.Audio;
using LotusSound.Infrastructure.Realtek;
using Xunit.Abstractions;

namespace LotusSound.HardwareTests;

/// <summary>Changes the jack functions of the real Realtek (through its console) and puts them back. Runs only with HARDWARE_RETASK=1.</summary>
public sealed class RetaskFactAttribute : FactAttribute
{
    public RetaskFactAttribute() { if (Environment.GetEnvironmentVariable("HARDWARE_RETASK") != "1") Skip = "Changes the real jacks: only with HARDWARE_RETASK=1."; }
}

[Collection("RealtekConsole")]
public class AutoLearnHardwareTests(ITestOutputHelper output)
{
    private sealed class Store : ILearnedRetaskStore
    {
        public LearnedRetask? Value;
        public LearnedRetask? Load() => Value;
        public void Save(LearnedRetask l) => Value = l;
        public void Clear() => Value = null;
    }

    private sealed class Ops : IOperationStore
    {
        private readonly ConcurrentDictionary<Guid, OperationRecord> all = new();
        public void Insert(OperationRecord r) => all[r.Id] = r;
        public void Update(OperationRecord r) => all[r.Id] = r;
        public OperationRecord? Get(Guid id) => all.TryGetValue(id, out var r) ? r : null;
        public IReadOnlyList<OperationRecord> List(int limit) => all.Values.OrderByDescending(r => r.CreatedAt).Take(limit).ToList();
    }

    private sealed class Logged(IRealtekConsole inner, ITestOutputHelper log) : IRealtekConsole
    {
        public bool IsInstalled => inner.IsInstalled;
        public bool IsOpen => inner.IsOpen;
        public bool TryOpen() => inner.TryOpen();
        public void Close() => inner.Close();
        public Task<ConsoleRead> ReadOpenPageAsync(CancellationToken c) => inner.ReadOpenPageAsync(c);
        public async Task<(ConsolePage? Page, ConsoleProblem Problem)> ReadJackPageAsync(CancellationToken c)
        {
            var r = await inner.ReadJackPageAsync(c);
            log.WriteLine($"page {r.Page?.PageId} {r.Problem}: " + string.Join(" | ", r.Page?.Lists.Select(l => $"{l.Index}:{l.Selected}({l.Options.Count})") ?? []));
            return r;
        }
        public async Task<ConsoleProblem> ApplyAsync(string p, IReadOnlyList<ConsoleChoice> ch, CancellationToken c)
        {
            var r = await inner.ApplyAsync(p, ch, c);
            var jacks = LotusSound.Core.Audio.AudioInterpreter.Interpret(await new CoreAudioReader().ReadAsync(c), DateTimeOffset.Now).Endpoints
                .Where(e => e.IsRealtek && e.State == LotusSound.Core.Audio.EndpointState.Active).SelectMany(e => e.Jacks.Select(j => $"{j.Location}{j.ColorHex}"));
            log.WriteLine($"{DateTime.Now:HH:mm:ss.f} apply {string.Join(", ", ch)} -> {r}; jacks now {string.Join(" ", jacks)}");
            return r;
        }
    }

    [HardwareFact]
    public async Task Reads_the_jack_page_even_when_the_console_is_closed()
    {
        var console = new RealtekConsoleAutomation();
        if (console.IsOpen) { console.Close(); await Task.Delay(1500); }
        if (Environment.GetEnvironmentVariable("MINIMIZED") == "1")
        {
            console.TryOpen(); await Task.Delay(4000);
            using var a = new FlaUI.UIA3.UIA3Automation();
            a.GetDesktop().FindFirstChild(cf => cf.ByName("Realtek Audio Console"))?.Patterns.Window.Pattern.SetWindowVisualState(FlaUI.Core.Definitions.WindowVisualState.Minimized);
            await Task.Delay(3000);
        }
        var started = DateTime.Now;
        var (page, problem) = await console.ReadJackPageAsync(CancellationToken.None);
        output.WriteLine($"read in {(DateTime.Now - started).TotalSeconds:0.0} s: {page?.PageId} {problem} lists={page?.Lists.Count}");
        console.Close();
        Assert.NotNull(page);
    }

    [HardwareFact]
    public async Task Prints_the_jacks_of_the_realtek_outputs()
    {
        var s = LotusSound.Core.Audio.AudioInterpreter.Interpret(await new CoreAudioReader().ReadAsync(CancellationToken.None), DateTimeOffset.Now);
        foreach (var e in s.Inputs.Where(e => e.IsRealtek))
            output.WriteLine($"INPUT {e.Name} [{e.State}]: {string.Join(", ", e.Jacks.Select(j => $"{j.Location}{j.ColorHex} {j.Plug}"))}");
        foreach (var j in LotusSound.Core.Connections.ConnectionClassifier.PhysicalJacks(s))
            output.WriteLine($"JACK {j.Location}{j.ColorHex} {j.Plug} input-now={j.IsInputNow} on {j.EndpointName}");
        foreach (var e in s.Endpoints.Where(e => e.IsRealtek))
            output.WriteLine($"{e.Name} [{e.State}] default={e.IsDefault}: {string.Join(", ", e.Jacks.Select(j => $"{j.Location}{j.ColorHex} {j.Plug}"))}");
    }

    [RetaskFact]
    public async Task Learns_caixa_blue_and_fone_green_by_itself_then_switches_both_ways()
    {
        var store = new Store();
        var console = new Logged(new RealtekConsoleAutomation(), output);
        var service = new RetaskService(new RealtekRegistryReader(), console, store, new CoreAudioReader(),
            new OperationJournal(new Ops(), TimeProvider.System), TimeProvider.System);

        var watch = VisibilityWatch.Start();
        var started = DateTime.Now;
        var learned = await service.AutoLearnAsync("#0000FF", "#00FF00", CancellationToken.None);
        output.WriteLine($"auto-learn: saved={learned.Saved} problem={learned.ProblemKey} in {(DateTime.Now - started).TotalSeconds:0.0} s");
        Assert.True(learned.Saved, learned.ProblemKey);
        var l = store.Value!;
        output.WriteLine($"caixa: {string.Join(", ", l.SpeakersChoices)} → {string.Join(" ", l.Speakers.Jacks)}");
        output.WriteLine($"fone:  {string.Join(", ", l.HeadphonesChoices)} → {string.Join(" ", l.Headphones.Jacks)}");
        var first = await service.CurrentAsync(CancellationToken.None);
        output.WriteLine($"now: {first}");

        var targets = new List<OutputTarget> { OutputTarget.Speakers, OutputTarget.Headphones };
        if (first is OutputTarget.Speakers) targets.Add(OutputTarget.Speakers); // ends as it was
        foreach (var target in targets)
        {
            await Task.Delay(SwitchRateLimit.Interval + TimeSpan.FromMilliseconds(200));
            started = DateTime.Now;
            var r = await service.SwitchAsync(target, CancellationToken.None);
            output.WriteLine($"switch {target}: {r.Status} {r.Check.State} now={r.Now} in {(DateTime.Now - started).TotalSeconds:0.0} s");
            Assert.Contains(r.Status, new[] { SwitchStatus.Done, SwitchStatus.AlreadyThere });
        }
        output.WriteLine(await watch.StopAsync());
    }
}
