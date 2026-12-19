using System.Text.Json;
using LotusSound.Core.Audio;
using LotusSound.Core.Journal;
using LotusSound.Core.Realtek;

namespace LotusSound.Tests;

/// <summary>Automatic learning: Lotus Sound finds which console list is which jack, then "only caixa" / "only fone".</summary>
public class AutoLearnTests
{
    private const string Instance = @"HDAUDIO\FUNC_01&VEN_10EC&DEV_0897&SUBSYS_1458A194&REV_1005\5&2D73551F&0&0001";
    private const string Out = "Saída do alto-falante frontal", In = "Entrada de linha", Phones = "Fone de ouvido", Mic = "Entrada de microfone";
    private const string Blue = "#0000FF", Green = "#00FF00";
    private static readonly string[] Full = [In, Phones, Out, "Saída do alto-falante traseiro"];
    private static readonly RawSnapshot Reference =
        JsonSerializer.Deserialize<RawSnapshot>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "reference-pc-snapshot.json")))!;

    /// <summary>The console after the format: blue = line in, green = front out, pink = mic, front lists disabled.</summary>
    private sealed class Console : IRealtekConsole, IRealtekDeviceReader, IAudioEndpointReader, ILearnedRetaskStore
    {
        public string?[] Lists = [In, Out, Mic, null, null];
        /// <summary>Which jack color each list really is (the console does not say; Lotus Sound must find out).</summary>
        public uint[] ColorOf = [0x0000FF, 0x00FF00, 0xFF00FF];
        public bool Installed = true, Opened, Unknown;
        public int Closes, Applies;
        public LearnedRetask? Stored;
        public bool IsInstalled => Installed;
        public bool IsOpen => Opened;
        public bool TryOpen() => Opened = true;
        public void Close() { Closes++; Opened = false; }
        public RealtekDevice? Find(string? a) => new(Instance, "6.0.9971.1");
        public Task<ConsoleRead> ReadOpenPageAsync(CancellationToken c) => Task.FromResult(new ConsoleRead(new ConsoleState("item1", Lists.ToList()), ConsoleProblem.None));
        public Task<(ConsolePage? Page, ConsoleProblem Problem)> ReadJackPageAsync(CancellationToken c)
        {
            Opened = true;
            var options = Unknown ? new[] { "Line input", "Speaker" } : Full;
            return Task.FromResult<(ConsolePage?, ConsoleProblem)>((new ConsolePage("item1", Lists.Select((o, i) =>
                new ConsoleList(i, o, o is not null, o is null ? [] : i == 1 ? [In, Phones, Out] : options)).ToList()), ConsoleProblem.None));
        }
        public Task<ConsoleProblem> ApplyAsync(string page, IReadOnlyList<ConsoleChoice> choices, CancellationToken c)
        {
            Applies++;
            foreach (var ch in choices) Lists[ch.Index] = ch.Option;
            return Task.FromResult(ConsoleProblem.None);
        }
        /// <summary>The Realtek output lists the rear jacks whose list is an output now.</summary>
        public Task<RawSnapshot> ReadAsync(CancellationToken c)
        {
            var playing = Lists.Select((o, i) => (o, i)).Where(x => x.o is Out or Phones).Select(x => ColorOf[x.i]).ToHashSet();
            var template = Reference.Endpoints.Single(e => e.Id.Contains("21197cf4")).Jacks![0];
            return Task.FromResult(Reference with
            {
                Endpoints = Reference.Endpoints.Select(e => !e.Id.Contains("21197cf4") ? e
                    : e with { Jacks = playing.Select(color => template with { Color = color }).ToList() }).ToList(),
            });
        }
        public LearnedRetask? Load() => Stored;
        public void Save(LearnedRetask l) => Stored = l;
        public void Clear() => Stored = null;
    }

    private static (RetaskService Service, Console Console, MemoryStore Ops) Make()
    {
        var fake = new Console(); var ops = new MemoryStore(); var clock = new FakeClock(DateTimeOffset.UnixEpoch);
        return (new RetaskService(fake, fake, fake, fake, new OperationJournal(ops, clock), clock, new RetaskTiming(TimeSpan.FromMilliseconds(1), TimeSpan.Zero)), fake, ops);
    }

    [Fact]
    public async Task Finds_each_jack_and_learns_only_caixa_and_only_fone_then_leaves_the_console_as_it_was()
    {
        var (s, c, ops) = Make();
        var result = await s.AutoLearnAsync(Blue, Green, default);
        Assert.True(result.Saved, result.ProblemKey);
        var l = c.Stored!;
        Assert.Equal([new(0, Out), new(1, In), new(2, Mic)], l.SpeakersChoices.OrderBy(c => c.Index));
        Assert.Equal([new(0, In), new(1, Out), new(2, Mic)], l.HeadphonesChoices.OrderBy(c => c.Index));
        Assert.Equal(["Rear#0000FF"], l.Speakers.Jacks);
        Assert.Equal(["Rear#00FF00"], l.Headphones.Jacks);
        Assert.Equal<string?>([In, Out, Mic, null, null], c.Lists.ToList());            // as it was found
        Assert.Equal(1, c.Closes);                                     // it opened the console, so it closes it
        Assert.Equal(OperationStatus.Verified, Assert.Single(ops.List(10)).Status);

        // And the learned switch works like a taught one.
        var sw = await s.SwitchAsync(OutputTarget.Speakers, default);
        Assert.Equal(SwitchStatus.Done, sw.Status);
        Assert.Equal<string?>([Out, In, Mic, null, null], c.Lists.ToList());
    }

    [Fact]
    public async Task Works_whatever_list_each_jack_is()
    {
        var (s, c, _) = Make();
        c.ColorOf = [0x00FF00, 0x0000FF, 0xFF00FF]; // green is the first list on this board
        Assert.True((await s.AutoLearnAsync(Blue, Green, default)).Saved);
        Assert.Equal([new(0, In), new(1, Out), new(2, Mic)], c.Stored!.SpeakersChoices.OrderBy(c => c.Index));
    }

    [Fact]
    public async Task Unknown_console_or_jack_is_refused_and_nothing_stays_changed()
    {
        var (s, c, ops) = Make();
        c.Unknown = true;
        Assert.Equal("Retask_Problem_AutoUnsupported", (await s.AutoLearnAsync(Blue, Green, default)).ProblemKey);
        Assert.Equal(0, c.Applies);

        (s, c, ops) = Make();
        Assert.Equal("Retask_Problem_AutoNoMatch", (await s.AutoLearnAsync("#FFA500", Green, default)).ProblemKey);
        Assert.Equal<string?>([In, Out, Mic, null, null], c.Lists.ToList());
        Assert.Null(c.Stored);
        Assert.Equal(OperationStatus.Reverted, Assert.Single(ops.List(10)).Status);

        Assert.Equal("Retask_Problem_AutoSameJack", (await s.AutoLearnAsync(Green, Green, default)).ProblemKey);
        c.Installed = false;
        Assert.Equal("Retask_Problem_Console_NotInstalled", (await s.AutoLearnAsync(Blue, Green, default)).ProblemKey);
    }
}
