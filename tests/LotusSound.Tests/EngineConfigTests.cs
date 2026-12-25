using LotusSound.Core.Domain;
using LotusSound.Core.Eq;
using LotusSound.Infrastructure.Eq;
using Xunit;

namespace LotusSound.Tests;

public class EngineConfigTests
{
    private static readonly EqPreset Preset = new("t", "Teste", "", [
        new EqBand(FilterKind.LowShelf, 100, 4, 0.7), new EqBand(FilterKind.Peaking, 1000, -3.5, 1.4),
        new EqBand(FilterKind.HighShelf, 8000, 2, 0.7), new EqBand(FilterKind.HighPass, 25, 0, 0.71), new EqBand(FilterKind.Peaking, 3000, 6, 2, Enabled: false)], -4);

    [Fact]
    public void Our_apo_text_becomes_the_same_filters_for_the_engine()
    {
        var engine = EngineConfig.FromApoText(ApoConfig.Build(Preset, "1c398037-7e78-46cb-9c94-2d60af7e0d0a"), power: true);
        Assert.Contains("preamp -4.0\n", engine);
        Assert.Contains("band LS 100 4.0 0.70\n", engine);
        Assert.Contains("band PK 1000 -3.5 1.40\n", engine);
        Assert.Contains("band HS 8000 2.0 0.70\n", engine);
        Assert.Contains("band HP 25 0.0 0.71\n", engine);
        Assert.DoesNotContain("3000", engine); // disabled band stays out
        Assert.DoesNotContain("bypass", engine);
    }

    [Fact]
    public void Power_off_lets_the_sound_pass_untouched()
    {
        var engine = EngineConfig.FromApoText(ApoConfig.Build(Preset, null), power: false);
        Assert.Contains("bypass 1", engine);
        Assert.DoesNotContain("band", engine);
    }

    [Fact]
    public void The_ab_comparison_file_has_only_the_matching_preamp()
    {
        var flat = EngineConfig.FromApoText(ApoConfig.Build(Preset, null, preampOverride: -1.5, bypass: true), power: true);
        Assert.Contains("preamp -1.5", flat);
        Assert.DoesNotContain("band", flat);
    }

    [Fact]
    public void Extras_are_written_only_when_set()
    {
        Assert.DoesNotContain("gain", EngineConfig.FromApoText(ApoConfig.Build(Preset, null), true, new EngineExtras()));
        var x = EngineConfig.FromApoText(ApoConfig.Build(Preset, null), true, new EngineExtras(-3, 0, Mono: true, Swap: true));
        Assert.Contains("gain -3.0 0.0", x); Assert.Contains("mono 1", x); Assert.Contains("swap 1", x);
    }

    [Theory]
    [InlineData("1c398037-7e78-46cb-9c94-2d60af7e0d0a", "{1C398037-7E78-46CB-9C94-2D60AF7E0D0A}.txt")]
    [InlineData("{1c398037-7e78-46cb-9c94-2d60af7e0d0a}", "{1C398037-7E78-46CB-9C94-2D60AF7E0D0A}.txt")]
    [InlineData("all", "default.txt")]
    [InlineData(null, "default.txt")]
    public void Each_output_has_its_own_file(string? device, string file) => Assert.Equal(file, EngineConfig.FileFor(device));

    [Fact]
    public void The_device_line_is_read_back() =>
        Assert.Equal("abc", EngineConfig.DeviceOf(ApoConfig.Build(Preset, "abc")));

    [Fact]
    public void Processing_is_ok_only_with_recent_sound_and_our_settings()
    {
        var now = new DateTime(2026, 12, 25, 2, 0, 0, DateTimeKind.Utc);
        var text = "engine 1.0\nprocess 1\nframes 96000\nrate 48000\nchannels 2\nsettings 1\nversion 3\nutc 2026-12-25T01:59:58Z\n";
        var s = EngineConfig.ParseStatus(text);
        Assert.NotNull(s);
        Assert.Equal(CheckState.Ok, EngineConfig.Processing(s, now).State);
        Assert.Equal(CheckState.NotVerified, EngineConfig.Processing(s, now.AddMinutes(1)).State);            // old: nothing playing now
        Assert.Equal(CheckState.Warning, EngineConfig.Processing(s with { SettingsFound = false }, now).State); // running, no EQ
        Assert.Equal(CheckState.NotVerified, EngineConfig.Processing(s with { Frames = 0 }, now).State);
        Assert.Equal(CheckState.NotVerified, EngineConfig.Processing(null, now).State);
        Assert.Null(EngineConfig.ParseStatus("garbage"));
    }

    [Fact]
    public async Task The_host_keeps_one_settings_file_and_never_touches_others()
    {
        var folder = Path.Combine(Path.GetTempPath(), "ls-engine-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(folder);
        try
        {
            File.WriteAllText(Path.Combine(folder, "backup-{X}.txt"), "keep");
            File.WriteAllText(Path.Combine(folder, "status-{X}.txt"), "keep");
            var host = new EngineHost(folder);
            Assert.Equal(ApoWriteOutcome.Written, await host.WriteAsync(ApoConfig.Build(Preset, null), ApoConfig.WithInclude(""), false, default));
            Assert.True(File.Exists(Path.Combine(folder, "default.txt")));
            var device = "1c398037-7e78-46cb-9c94-2d60af7e0d0a";
            Assert.Equal(ApoWriteOutcome.Written, await host.WriteAsync(ApoConfig.Build(Preset, device), ApoConfig.WithInclude(""), false, default));
            Assert.True(File.Exists(Path.Combine(folder, "default.txt"))); // other outputs keep the "all" settings
            Assert.True(File.Exists(Path.Combine(folder, EngineConfig.FileFor(device))));
            Assert.Equal("keep", File.ReadAllText(Path.Combine(folder, "backup-{X}.txt")));
            Assert.Equal("keep", File.ReadAllText(Path.Combine(folder, "status-{X}.txt")));
            Assert.True(ApoConfig.HasInclude(host.ReadConfig()!));
            Assert.Contains("band PK 1000", host.ReadEngineFile(new ApoDevice("", "", true, true, device)));
            Assert.Equal(ApoWriteOutcome.Written, await host.WriteAsync(ApoConfig.Build(Preset, device), "", false, default));
            Assert.Contains("bypass 1", host.ReadEngineFile(new ApoDevice("", "", true, true, device)));
            Assert.Equal(ApoWriteOutcome.Written, await host.WriteAsync("# off\n", "", false, default)); // power off for all
            Assert.False(File.Exists(Path.Combine(folder, EngineConfig.FileFor(device))));
            Assert.Contains("bypass 1", File.ReadAllText(Path.Combine(folder, "default.txt")));
        }
        finally { Directory.Delete(folder, true); }
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(50, -6.02)]
    [InlineData(-50, -6.02)]
    [InlineData(100, -60)]
    [InlineData(99.99, -60)]
    public void Balance_lowers_only_the_other_side(double balance, double db) =>
        Assert.Equal(db, LotusSound.Core.ViewModels.EqualizerViewModel.SideDb(balance), 2);

    [Fact]
    public async Task Without_the_engine_folder_nothing_is_written()
    {
        var host = new EngineHost(Path.Combine(Path.GetTempPath(), "ls-missing-" + Guid.NewGuid().ToString("N")));
        Assert.Equal(ApoWriteOutcome.Failed, await host.WriteAsync("x", "y", false, default));
    }
}

public class UpdateDisplayTests
{
    [Theory]
    [InlineData("v0.9.3-beta", "0.9.3 Beta")]
    [InlineData("v1.0.0", "1.0.0")]
    [InlineData("0.9.2-rc", "0.9.2 Rc")]
    public void Tags_are_shown_as_people_read_them(string tag, string shown) =>
        Assert.Equal(shown, LotusSound.Core.ViewModels.MaintenanceViewModel.DisplayTag(tag));

    [Fact]
    public void Release_notes_lose_their_markdown_marks() =>
        Assert.Equal("Lotus Sound 0.9.2\n\n• Motor de som\n• Mais rápido", LotusSound.Core.ViewModels.MaintenanceViewModel.PlainNotes("## Lotus Sound 0.9.2\r\n\r\n- **Motor** de som\n* Mais rápido\n"));
}
