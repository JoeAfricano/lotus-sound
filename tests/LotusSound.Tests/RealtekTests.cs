using System.Text.Json;
using LotusSound.Core.Audio;
using LotusSound.Core.Domain;
using LotusSound.Core.Journal;
using LotusSound.Core.Realtek;

namespace LotusSound.Tests;

public class RealtekTests
{
    private const string Instance = @"HDAUDIO\FUNC_01&VEN_10EC&DEV_0897&SUBSYS_1458A194&REV_1005\5&2D73551F&0&0001";
    private static readonly RealtekDevice Device = new(Instance, "6.0.9235.1");
    private const string Speaker = "Saída do alto-falante frontal", LineIn = "Entrada de linha", Phones = "Fone de ouvido", Mic = "Entrada de microfone";

    private static RawSnapshot Load(string name) =>
        JsonSerializer.Deserialize<RawSnapshot>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name)))!;

    private static readonly RawSnapshot Caixa = Load("reference-pc-snapshot.json");      // rear green + blue on the output
    private static readonly RawSnapshot Fone = Load("reference-pc-snapshot-fone.json");  // rear green only

    [Fact]
    public void Adapter_id_becomes_the_device_instance()
    {
        Assert.Equal(Instance, AdapterIds.ToInstanceId(@"{2}.\\?\hdaudio#func_01&ven_10ec&dev_0897&subsys_1458a194&rev_1005#5&2d73551f&0&0001#{6994ad04-93ef-11d0-a3cc-00a0c9223196}\topo00"));
        Assert.Null(AdapterIds.ToInstanceId("garbage"));
        Assert.Null(AdapterIds.ToInstanceId(null));
    }

    [Fact]
    public void Only_one_switch_every_five_seconds()
    {
        var clock = new FakeClock(DateTimeOffset.UnixEpoch);
        var limit = new SwitchRateLimit(clock);
        Assert.True(limit.TryEnter());
        clock.Now += TimeSpan.FromSeconds(4); Assert.False(limit.TryEnter());
        clock.Now += TimeSpan.FromSeconds(2); Assert.True(limit.TryEnter());
    }

    /// <summary>A simulated Realtek console: rear blue, green, pink and the two disabled front lists, like the reference PC.</summary>
    private sealed class FakeConsole : IRealtekConsole, IRealtekDeviceReader, IAudioEndpointReader, ILearnedRetaskStore
    {
        public string?[] Lists = [Speaker, Phones, LineIn, null, null];
        public bool Open = true, Ignores, Hidden;
        public int Applies;
        public RealtekDevice? Present = Device;
        public LearnedRetask? Stored;
        public bool IsInstalled => true;
        public bool TryOpen() => true;
        public RealtekDevice? Find(string? adapter) => Present;
        public Task<RawSnapshot> ReadAsync(CancellationToken c) => Task.FromResult(Lists[0] == Speaker ? Caixa : Fone);
        public bool IsOpen => Open;
        public void Close() { }
        public Task<(ConsolePage? Page, ConsoleProblem Problem)> ReadJackPageAsync(CancellationToken c) => Task.FromResult<(ConsolePage?, ConsoleProblem)>((null, ConsoleProblem.PageNotFound));
        public Task<ConsoleRead> ReadOpenPageAsync(CancellationToken c) =>
            Task.FromResult(Open ? new ConsoleRead(new ConsoleState("item1", Lists.ToList()), ConsoleProblem.None) : new ConsoleRead(null, ConsoleProblem.NotOpen));
        public Task<ConsoleProblem> ApplyAsync(string page, IReadOnlyList<ConsoleChoice> choices, CancellationToken c)
        {
            Applies++;
            if (Hidden) return Task.FromResult(ConsoleProblem.OptionNotFound);
            if (!Ignores) foreach (var ch in choices) Lists[ch.Index] = ch.Option;
            Ignores = false;
            return Task.FromResult(ConsoleProblem.None);
        }
        public LearnedRetask? Load() => Stored;
        public void Save(LearnedRetask l) => Stored = l;
        public void Clear() => Stored = null;
    }

    private static (RetaskService Service, FakeConsole Console, MemoryStore Ops, FakeClock Clock) Make()
    {
        var fake = new FakeConsole(); var ops = new MemoryStore(); var clock = new FakeClock(DateTimeOffset.UnixEpoch);
        var service = new RetaskService(fake, fake, fake, fake, new OperationJournal(ops, clock), clock, new RetaskTiming(TimeSpan.FromMilliseconds(1), TimeSpan.Zero));
        return (service, fake, ops, clock);
    }

    private static async Task Teach(RetaskService s, FakeConsole c)
    {
        Assert.Null((await s.CaptureAsync(LearnStep.Speakers, default)).ProblemKey);
        c.Lists[0] = LineIn; c.Lists[2] = Mic; // the user switched; the console also moved the pink jack by itself
        var learned = await s.CaptureAsync(LearnStep.Headphones, default);
        Assert.True(learned.Saved);
        Assert.Equal(2, learned.ChangedLists);
    }

    [Fact]
    public async Task Teaching_keeps_every_enabled_list_of_both_states_and_the_jack_signatures()
    {
        var (s, c, _, _) = Make();
        await Teach(s, c);
        var l = c.Stored!;
        Assert.Equal("item1", l.PageId);
        Assert.Equal([new(0, Speaker), new(1, Phones), new(2, LineIn)], l.SpeakersChoices);
        Assert.Equal([new(0, LineIn), new(1, Phones), new(2, Mic)], l.HeadphonesChoices);
        Assert.Equal(2, l.Speakers.Jacks.Count); // green + blue
        Assert.Single(l.Headphones.Jacks);       // green only
        Assert.Equal(OutputTarget.Headphones, await s.CurrentAsync(default));
    }

    [Fact]
    public async Task Teaching_needs_the_console_open_and_a_real_change()
    {
        var (s, c, _, _) = Make();
        c.Open = false;
        Assert.Equal("Retask_Problem_Console_NotOpen", (await s.CaptureAsync(LearnStep.Speakers, default)).ProblemKey);
        c.Open = true;
        Assert.Equal("Retask_Problem_StepOrder", (await s.CaptureAsync(LearnStep.Headphones, default)).ProblemKey);
        await s.CaptureAsync(LearnStep.Speakers, default);
        Assert.Equal("Retask_Problem_NothingChanged", (await s.CaptureAsync(LearnStep.Headphones, default)).ProblemKey);
        Assert.Null(c.Stored);
    }

    [Fact]
    public async Task Switch_makes_the_learned_choice_and_is_verified_by_the_jacks()
    {
        var (s, c, ops, clock) = Make();
        await Teach(s, c);
        var result = await s.SwitchAsync(OutputTarget.Speakers, default);
        Assert.Equal(SwitchStatus.Done, result.Status);
        Assert.Equal(OutputTarget.Speakers, result.Now);
        Assert.True(c.Lists.SequenceEqual([Speaker, Phones, LineIn, null, null]));
        Assert.Equal(OperationStatus.Verified, ops.List().Single().Status);

        clock.Now += TimeSpan.FromSeconds(6);
        Assert.Equal(SwitchStatus.Done, (await s.SwitchAsync(OutputTarget.Headphones, default)).Status);
        Assert.Equal(SwitchStatus.AlreadyThere, (await s.SwitchAsync(OutputTarget.Headphones, default)).Status);
    }

    [Fact]
    public async Task A_switch_that_does_not_move_the_jacks_is_put_back_automatically()
    {
        var (s, c, ops, _) = Make();
        await Teach(s, c);
        c.Ignores = true; // the console accepted the click but nothing changed in Windows
        var result = await s.SwitchAsync(OutputTarget.Speakers, default);
        Assert.Equal(SwitchStatus.RevertedAfterFailure, result.Status);
        Assert.Equal(2, c.Applies);
        Assert.Equal(OutputTarget.Headphones, result.Now);
        var op = ops.List().Single();
        Assert.Equal(OperationStatus.Reverted, op.Status);
        Assert.Equal(CheckState.Failure, op.VerificationState);
    }

    [Fact]
    public async Task Console_problems_too_fast_switches_and_a_new_driver_are_reported()
    {
        var (s, c, ops, clock) = Make();
        await Teach(s, c);
        c.Hidden = true;
        var hidden = await s.SwitchAsync(OutputTarget.Speakers, default);
        Assert.Equal(SwitchStatus.ConsoleProblem, hidden.Status);
        Assert.Equal(ConsoleProblem.OptionNotFound, hidden.Console);
        Assert.Equal(OperationStatus.Failed, ops.List().Single().Status);
        c.Hidden = false;
        Assert.Equal(SwitchStatus.TooSoon, (await s.SwitchAsync(OutputTarget.Speakers, default)).Status);

        clock.Now += TimeSpan.FromSeconds(6);
        c.Present = Device with { DriverVersion = "6.0.9300.1" };
        Assert.Equal(SwitchStatus.DriverChanged, (await s.SwitchAsync(OutputTarget.Speakers, default)).Status);
    }

    [Fact]
    public async Task Switching_before_teaching_says_not_learned()
    {
        var (s, _, _, _) = Make();
        Assert.Equal(SwitchStatus.NotLearned, (await s.SwitchAsync(OutputTarget.Speakers, default)).Status);
    }
}
