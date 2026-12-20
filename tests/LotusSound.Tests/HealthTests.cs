using LotusSound.Core.Audio;
using LotusSound.Core.Connections;
using LotusSound.Core.Domain;
using LotusSound.Core.Eq;
using LotusSound.Core.Health;
using LotusSound.Core.Journal;

namespace LotusSound.Tests;

public class HealthTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
    private static RawEndpoint E(string id, string name, string adapter, uint rate = 48000) => new(id, name, adapter, null, 1, null, null, null, rate);

    private static HealthInputs Inputs(ConnectionCase? c = ConnectionCase.SameDevice, bool learned = true, ApoStatus? apo = null, string? ours = null,
        RawSnapshot? raw = null, bool lockOn = false, params OperationRecord[] journal) =>
        new(raw ?? new RawSnapshot([E("a", "Alto-falantes", "Realtek(R) Audio")], "a", "a"),
            c is null ? null : new ConnectionPlan(c.Value, [], null, null), learned, apo ?? ApoStatus.Missing, ours, journal, lockOn, Now);

    private static OperationRecord Op(string module, OperationStatus status, DateTimeOffset at) =>
        new(Guid.NewGuid(), at, module, "k", "t", "{}", null, status, null, null, null, null);

    private static CheckState State(HealthInputs i, string key) => HealthChecks.Run(i).Single(c => c.Key == key).Result.State;

    [Fact]
    public void Weights_add_up_to_100_and_not_verified_never_counts()
    {
        Assert.Equal(100, HealthChecks.Weights.Values.Sum());
        var checks = HealthChecks.Run(Inputs());
        Assert.Equal(9, checks.Count);
        // Verified here: connections OK (25) and rates OK (5); everything else is NOT VERIFIED on this PC.
        Assert.Equal(100, HealthChecks.Score(checks));
        Assert.Equal(50, HealthChecks.Score([new("connections", CheckResult.Warning("teach"), "", 25), new("rates", CheckResult.NotVerified("x"), "", 5)]));
        Assert.Null(HealthChecks.Score([new("spatial", CheckResult.NotVerified("x"), "", 0)]));
    }

    [Fact]
    public void Connections_check_follows_the_case_and_the_learning()
    {
        Assert.Equal(CheckState.Ok, State(Inputs(), "connections"));
        Assert.Equal(CheckState.Warning, State(Inputs(learned: false), "connections"));
        Assert.Equal(CheckState.Warning, State(Inputs(ConnectionCase.Incomplete), "connections"));
        Assert.Equal(CheckState.NotVerified, State(Inputs(ConnectionCase.NoDetection), "connections"));
        Assert.Equal(CheckState.NotVerified, State(Inputs(c: null), "connections"));
    }

    [Fact]
    public void Equalizer_and_enhancements_need_the_APO_and_are_never_claimed_without_it()
    {
        Assert.Equal(CheckState.NotVerified, State(Inputs(), "eq"));
        var registeredOff = new ApoStatus(true, "c", "1.4", [new("{x}", "Alto-falantes", true, false, "x")]);
        Assert.Equal(CheckState.Failure, State(Inputs(apo: registeredOff), "enhancements"));
        Assert.Equal(CheckState.Warning, State(Inputs(apo: registeredOff), "eq"));
        var good = ApoConfig.Build(new EqPreset("p", "P", "", [new(FilterKind.Peaking, 1000, 2, 1)]), "x");
        Assert.Equal(CheckState.Ok, State(Inputs(apo: registeredOff with { Devices = [new("{x}", "A", true, true, "x")] }, ours: good), "eq"));
        Assert.Equal(CheckState.Failure, State(Inputs(apo: registeredOff with { Devices = [] }), "eq"));
    }

    [Fact]
    public void Bluetooth_call_mode_rates_and_default_output_are_read_from_evidence()
    {
        var bt = new RawSnapshot([E("s", "Fones (WH-1000XM4 Stereo)", "WH-1000XM4"), E("h", "Fone (WH-1000XM4 Hands-Free AG Audio)", "WH-1000XM4 Hands-Free", 16000)], "h", "h");
        Assert.Equal(CheckState.Warning, State(Inputs(raw: bt), "bluetooth"));
        Assert.Equal(CheckState.Ok, State(Inputs(raw: bt with { DefaultId = "s" }), "bluetooth"));
        Assert.Equal(CheckState.NotVerified, State(Inputs(), "bluetooth"));
        Assert.Equal(CheckState.Warning, State(Inputs(raw: bt), "rates"));
        Assert.Contains("16000 Hz", HealthChecks.Run(Inputs(raw: bt)).Single(c => c.Key == "rates").Evidence);
        Assert.Equal(CheckState.NotVerified, State(Inputs(raw: new RawSnapshot([new("a", "A", null, null, 1, null, null, null)], "a", "a")), "rates"));

        Assert.Equal(CheckState.NotVerified, State(Inputs(), "default"));
        Assert.Equal(CheckState.Ok, State(Inputs(lockOn: true, journal: Op("output-lock", OperationStatus.Verified, Now.AddDays(-2))), "default"));
        Assert.Equal(CheckState.Warning, State(Inputs(lockOn: true, journal: Op("output-lock", OperationStatus.Verified, Now.AddHours(-3))), "default"));
    }

    [Fact]
    public void Missions_come_from_real_progress()
    {
        var m = Missions.From(Inputs(journal: Op("quick-switch", OperationStatus.Verified, Now)), new HashSet<string> { "channels" });
        Assert.Equal([true, true, true, false, true, false], m.Select(x => x.Done));
    }

    [Fact]
    public void Channel_test_finds_swapped_and_mono_outputs()
    {
        ChannelVerdict Play(Func<Side, Side> heard)
        {
            var t = new ChannelTest(new Random(3));
            while (t.Current is { } s) t.Answer(heard(s));
            return t.Verdict();
        }
        Assert.Equal(ChannelVerdict.Correct, Play(s => s));
        Assert.Equal(ChannelVerdict.Swapped, Play(s => s switch { Side.Left => Side.Right, Side.Right => Side.Left, _ => s }));
        Assert.Equal(ChannelVerdict.MaybeMono, Play(_ => Side.Center));
    }

    [Fact]
    public void ABX_luck_is_the_binomial_tail()
    {
        Assert.Equal(1, AbxTest.Luck(0, 8), 6);
        Assert.Equal(1 / 256.0, AbxTest.Luck(8, 8), 6);
        Assert.Equal(9 / 256.0, AbxTest.Luck(7, 8), 6);  // 3.5%: heard
        Assert.Equal(37 / 256.0, AbxTest.Luck(6, 8), 6); // 14.5%: could be luck
        var t = new AbxTest(new Random(1));
        foreach (var x in t.XIsA) t.Answer(x);
        Assert.True(t.Finished);
        Assert.Equal(8, t.Correct);
    }

    [Fact]
    public void Test_sounds_are_quiet_level_matched_and_valid_wav()
    {
        var left = TestSounds.Tone(Side.Left);
        Assert.Equal(0, left.Where((_, i) => i % 2 == 1).Max(Math.Abs));
        Assert.True(left.Max(Math.Abs) <= 0.2f);
        var noise = TestSounds.PinkNoise(0.5, 7);
        var eq = TestSounds.WithEq(noise, [new(FilterKind.LowShelf, 100, 12, 0.7)]);
        Assert.Equal(TestSounds.Rms(noise), TestSounds.Rms(eq), 3);
        Assert.True(eq.Max(Math.Abs) <= 0.951f);
        var wav = TestSounds.Wav(noise);
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(wav, 0, 4));
        Assert.Equal(44 + noise.Length * 2, wav.Length);
    }

    [Fact]
    public void Report_has_date_version_build_drivers_and_every_check()
    {
        var checks = HealthChecks.Run(Inputs());
        var c = new HealthReport.Context(Now, "0.1.0", "10.0.26300", ["Realtek Audio 6.0.9971.1"], HealthChecks.Score(checks));
        var json = HealthReport.Json(c, checks);
        Assert.Contains("\"windowsBuild\": \"10.0.26300\"", json);
        Assert.Contains("Realtek Audio 6.0.9971.1", json);
        Assert.Equal(9, System.Text.Json.JsonDocument.Parse(json).RootElement.GetProperty("checks").GetArrayLength());
        var html = HealthReport.Html(c, checks.Select(x => (x, "<b>" + x.Key, x.Result.State.ToString(), "e", "")).ToList(), k => k);
        Assert.Contains("&lt;b&gt;connections", html); // encoded
        Assert.Contains("100/100", html);
    }
}
