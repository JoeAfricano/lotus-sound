using LotusSound.Core.Abstractions;
using LotusSound.Core.Domain;
using LotusSound.Core.Eq;
using LotusSound.Core.Journal;
using LotusSound.Core.Localization;
using LotusSound.Core.ViewModels;

namespace LotusSound.Tests;

public class EqualizerTests
{
    private sealed class Quiet : IAppLog { public void Info(string m) { } public void Warning(string m, Exception? e = null) { } }
    private sealed class Settings : ISettingsStore
    {
        public readonly Dictionary<string, string> Values = [];
        public string? Get(string key) => Values.GetValueOrDefault(key);
        public void Set(string key, string value) => Values[key] = value;
    }

    private sealed class Host(bool installed = true, bool writable = true) : IApoHost
    {
        public string? Config = "Preamp: -3 dB\nInclude: example.txt\n";
        public string? Ours;
        public ApoWriteOutcome Next = ApoWriteOutcome.Written;
        public ApoStatus Detect() => installed
            ? new(true, @"C:\fake\config", "1.4.2", [new("{0.0.0.00000000}.{abc}", "Alto-falantes", true, true, "abc"), new("{0.0.0.00000000}.{def}", "HDMI", false, false, "def")])
            : ApoStatus.Missing;
        public string? ReadConfig() => Config;
        public string? ReadOurs() => Ours;
        public bool CanWriteDirectly => writable;
        public Task<ApoWriteOutcome> WriteAsync(string ours, string config, bool mayElevate, CancellationToken c)
        {
            if (!mayElevate && !writable) return Task.FromResult(ApoWriteOutcome.Refused);
            if (Next == ApoWriteOutcome.Written) { Ours = ours; Config = config; }
            return Task.FromResult(Next);
        }
    }

    [Fact]
    public void RBJ_filters_have_the_textbook_shape()
    {
        var peak = new EqBand(FilterKind.Peaking, 1000, 6, 1);
        Assert.Equal(6, EqMath.Response(peak, 1000), 1);
        Assert.InRange(EqMath.Response(peak, 50), -0.1, 0.2);
        Assert.Equal(-6, EqMath.Response(peak with { Gain = -6 }, 1000), 1);
        Assert.Equal(8, EqMath.Response(new EqBand(FilterKind.LowShelf, 200, 8, 0.7), 25), 0);
        Assert.Equal(-5, EqMath.Response(new EqBand(FilterKind.HighShelf, 4000, -5, 0.7), 18000), 0);
        Assert.Equal(-3, EqMath.Response(new EqBand(FilterKind.LowPass, 5000, 0, 0.7071), 5000), 1);
        Assert.Equal(-3, EqMath.Response(new EqBand(FilterKind.HighPass, 80, 0, 0.7071), 80), 1);
        Assert.Equal(0, EqMath.Response(peak with { Enabled = false }, 1000));
    }

    [Fact]
    public void Automatic_preamp_removes_the_highest_boost_and_never_adds_gain()
    {
        Assert.Equal(-6, EqMath.AutoPreamp([new(FilterKind.Peaking, 1000, 6, 1)]), 0);
        Assert.Equal(0, EqMath.AutoPreamp([new(FilterKind.Peaking, 1000, -6, 1)]));
        Assert.Equal(0, EqMath.AutoPreamp([]));
        Assert.Equal(0, EqMath.LoudnessChange([], 0), 3);
        // A boost compensated by its preamp ends quieter overall: the A/B uses this so "with EQ" is not just "louder".
        Assert.True(EqMath.LoudnessChange([new(FilterKind.Peaking, 1000, 6, 1)], -6) < 0);
    }

    [Fact]
    public void Band_values_are_kept_inside_the_documented_limits()
    {
        var b = new EqBand(FilterKind.Peaking, 5, 40, 50).Clamped();
        Assert.Equal((20.0, 15.0, 10.0), (b.Frequency, b.Gain, b.Q));
        Assert.Equal(0, new EqBand(FilterKind.LowPass, 1000, 9, 1).Clamped().Gain);
    }

    [Fact]
    public void AutoEq_files_are_read_and_bad_lines_are_reported()
    {
        const string file = "Preamp: -6.4 dB\nFilter 1: ON LSC Fc 105 Hz Gain 6.2 dB Q 0.70\nFilter 2: ON PK Fc 2600 Hz Gain -3,5 dB Q 1.41\nFilter 3: OFF PK Fc 100 Hz Gain 1 dB Q 1\nFilter 4: ON HSC Fc 10000 Hz Gain 40 dB Q 0.70\n";
        var r = AutoEqParser.Parse(file, "Fone X");
        Assert.NotNull(r.Preset);
        Assert.Equal(-6.4, r.Preset!.Preamp);
        Assert.Equal([FilterKind.LowShelf, FilterKind.Peaking, FilterKind.HighShelf], r.Preset.Bands.Select(b => b.Kind));
        Assert.Equal(-3.5, r.Preset.Bands[1].Gain);
        Assert.Equal(15, r.Preset.Bands[2].Gain); // clamped and reported
        Assert.Single(r.Problems);
        Assert.Null(AutoEqParser.Parse("hello", "x").Preset);
    }

    [Fact]
    public void Generated_APO_text_uses_the_documented_syntax_and_only_adds_one_include()
    {
        var preset = new EqPreset("p", "Passos", "", [new(FilterKind.Peaking, 2500, 3, 1.2), new(FilterKind.LowPass, 18000, 0, 0.71)]);
        var text = ApoConfig.Build(preset, "abc;evil\nInclude: x");
        Assert.Contains("Device: abcevilInclude: x", text); // no line break or second pattern can be injected
        Assert.Contains("Preamp: -3.0 dB", text);
        Assert.Contains("Filter 1: ON PK Fc 2500 Hz Gain 3.0 dB Q 1.20", text);
        Assert.Contains("Filter 2: ON LPQ Fc 18000 Hz Q 0.71", text);
        Assert.True(ApoConfig.IsValid(text));
        Assert.True(ApoConfig.IsValid(ApoConfig.Build(new EqPreset("n", "Neutro", "", []), null)));

        var config = "Preamp: -3 dB\r\nInclude: example.txt";
        var once = ApoConfig.WithInclude(config);
        Assert.Equal(config + "\r\nInclude: LotusSound.txt\r\n", once);
        Assert.Equal(once, ApoConfig.WithInclude(once));
    }

    [Fact]
    public async Task Apply_writes_with_journal_and_read_back_and_undo_restores_both_files()
    {
        var host = new Host(); var ops = new MemoryStore();
        var service = new EqualizerService(host, new OperationJournal(ops, TimeProvider.System), new Quiet(), Path.Combine(Path.GetTempPath(), "ls-eq-" + Guid.NewGuid()));
        var preset = new EqPreset("p", "Graves", "", [new(FilterKind.LowShelf, 100, 6, 0.7)]);
        Assert.Equal(EqApplyOutcome.Applied, await service.ApplyAsync(preset, host.Detect().Devices[0], CancellationToken.None));
        Assert.EndsWith("Include: LotusSound.txt\n", host.Config);
        Assert.StartsWith("Preamp: -3 dB\nInclude: example.txt\n", host.Config); // the user's lines are untouched
        Assert.Contains("Device: abc", host.Ours);
        var record = Assert.Single(ops.List(10));
        Assert.Equal(OperationStatus.Verified, record.Status);

        Assert.True(await service.UndoAsync(CancellationToken.None));
        Assert.Equal("Preamp: -3 dB\nInclude: example.txt\n", host.Config);
        Assert.False(service.CanUndo);

        host.Next = ApoWriteOutcome.Refused;
        Assert.Equal(EqApplyOutcome.Refused, await service.ApplyAsync(preset, null, CancellationToken.None));
        Assert.Equal(EqApplyOutcome.NotInstalled, await new EqualizerService(new Host(installed: false), new OperationJournal(ops, TimeProvider.System), new Quiet(), Path.GetTempPath()).ApplyAsync(preset, null, CancellationToken.None));
    }

    [Fact]
    public void The_watch_never_claims_the_sound_is_processed()
    {
        var host = new Host();
        var service = new EqualizerService(host, new OperationJournal(new MemoryStore(), TimeProvider.System), new Quiet(), Path.GetTempPath());
        var checks = service.Checks(host.Detect().Devices[1]).ToDictionary(c => c.Key, c => c.Result.State);
        Assert.Equal(CheckState.Failure, checks["registered"]);
        Assert.Equal(CheckState.Failure, checks["enhancements"]);
        Assert.Equal(CheckState.Warning, checks["include"]);
        Assert.Equal(CheckState.NotVerified, checks["processing"]);
        Assert.Equal(CheckState.NotVerified, Assert.Single(new EqualizerService(new Host(installed: false), new OperationJournal(new MemoryStore(), TimeProvider.System), new Quiet(), "").Checks(null)).Result.State);
    }

    [Fact]
    public async Task Screen_model_shows_presets_imports_and_exports_and_compares_only_when_writable()
    {
        var host = new Host(writable: false); var settings = new Settings();
        var service = new EqualizerService(host, new OperationJournal(new MemoryStore(), TimeProvider.System), new Quiet(), Path.GetTempPath());
        var vm = new EqualizerViewModel(service, host, settings, new TextCatalog("pt-BR"), "10.0.26300");
        vm.Activate();
        Assert.Equal(["Neutro", "Passos (FPS competitivo)", "Cinema", "Voz clara", "Graves", "Noite (volume baixo)", "Passos forte (Battle royale)", "Aventura (mundo aberto)", "Corrida", "Música", "Menos chiado (fone agudo)", "Caixinhas pequenas"], vm.Presets.Select(p => p.Name));
        Assert.Equal(6, vm.Checks.Count);
        vm.PresetIndex = 4;
        Assert.True(vm.Preamp < 0);
        Assert.Equal(200, vm.Curve.Count);
        Assert.False(vm.CanCompare);
        await vm.CompareAsync(false);
        Assert.StartsWith("Comparação indisponível", vm.Status);

        Assert.True(vm.ImportAutoEq("Preamp: -2 dB\nFilter: ON PK Fc 3000 Hz Gain 2 dB Q 1", "Meu fone.txt"));
        Assert.Equal("Meu fone", vm.Presets[vm.PresetIndex].Name);
        var exported = vm.Export();
        Assert.True(vm.ImportFile(exported));
        Assert.Equal(EqPresets.BuiltIn(k => k).Count + 2, vm.Presets.Count);
        Assert.Contains("Meu fone", settings.Values[EqualizerViewModel.PresetsKey]);

        for (var i = 0; i < 12; i++) vm.AddBand();
        Assert.Equal(EqPreset.MaxBands, vm.Bands.Count);
        Assert.False(vm.CanAddBand);

        settings.Values[EqualizerViewModel.BuildKey] = "10.0.26100";
        vm.Activate();
        Assert.Contains("10.0.26100 → 10.0.26300", vm.Status);
    }

    [Fact]
    public async Task Quick_tone_controls_add_gentle_filters_are_saved_and_the_switch_turns_the_effect_off_and_on()
    {
        var host = new Host(); var settings = new Settings();
        var service = new EqualizerService(host, new OperationJournal(new MemoryStore(), TimeProvider.System), new Quiet(), Path.GetTempPath());
        var vm = new EqualizerViewModel(service, host, settings, new TextCatalog("pt-BR"), "10.0.26300");
        vm.Activate();
        vm.PresetIndex = 0; // Neutro: no bands
        Assert.Empty(vm.CurrentPreset().Bands);
        vm.ToneBass = 9; // clamped to 6
        vm.ToneClarity = 2.3; // rounded to 2.5
        Assert.Equal([6.0, 2.5], vm.CurrentPreset().Bands.Select(b => b.Gain));
        Assert.Equal("6;2.5;0", settings.Values[EqualizerViewModel.ToneKey]);
        Assert.True(vm.HasTone);
        Assert.True(new EqualizerViewModel(service, host, settings, new TextCatalog("pt-BR"), "x").HasTone); // kept for next time

        Assert.False(vm.Power);
        await vm.SetPowerAsync(true);
        Assert.True(vm.Power);
        Assert.Contains("LSC Fc 105 Hz Gain 6.0 dB", host.ReadOurs());
        await vm.SetPowerAsync(false);
        Assert.False(vm.Power);
        Assert.Equal("Efeito desligado e conferido. Ligue de novo quando quiser.", vm.Status);
        vm.ResetTone();
        Assert.False(vm.HasTone);
    }
}

public class SpectrumTests
{
    [Fact]
    public void A_1_kHz_tone_lights_the_band_around_1_kHz_and_silence_lights_nothing()
    {
        var analyzer = new SpectrumAnalyzer(48000);
        Assert.All(analyzer.Compute(), l => Assert.Equal(0f, l));
        var tone = Enumerable.Range(0, SpectrumAnalyzer.Size).Select(i => (float)(0.5 * Math.Sin(2 * Math.PI * 1000 * i / 48000))).ToArray();
        analyzer.Push(tone);
        var levels = analyzer.Compute();
        var loudest = Array.IndexOf(levels, levels.Max());
        Assert.InRange(SpectrumAnalyzer.Centre(loudest), 850, 1200);
        Assert.InRange(levels[loudest], 0.8f, 1f); // −6 dBFS sine ≈ 0.9
        Assert.True(levels[5] < 0.3f && levels[45] < 0.3f); // far bands stay low
    }
}

public class TestSceneTests
{
    [Theory]
    [InlineData(TestScenes.Scene.Footsteps)] [InlineData(TestScenes.Scene.Gunfight)] [InlineData(TestScenes.Scene.Voices)]
    [InlineData(TestScenes.Scene.Ambience)] [InlineData(TestScenes.Scene.Music)]
    public void Every_scene_is_an_8_second_stereo_loop_under_minus_6_dBFS_and_not_silent(TestScenes.Scene scene)
    {
        var s = TestScenes.Build(scene);
        Assert.Equal(LotusSound.Core.Health.TestSounds.Rate * 8 * 2, s.Length);
        Assert.InRange(s.Max(Math.Abs), 0.3f, 0.5001f);
        Assert.True(LotusSound.Core.Health.TestSounds.Rms(s) > 0.01);
        Assert.Equal(s, TestScenes.Build(scene)); // same every time
    }
}
