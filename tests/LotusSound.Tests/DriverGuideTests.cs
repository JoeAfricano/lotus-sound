using LotusSound.Core.Abstractions;
using LotusSound.Core.Domain;
using LotusSound.Core.Drivers;
using LotusSound.Core.Localization;
using LotusSound.Core.ViewModels;
using LotusSound.Infrastructure.Drivers;

namespace LotusSound.Tests;

public class DriverGuideTests
{
    private static readonly PcInventory Reference = new FakePcInventoryReader().Read();

    private static DriverStep Step(PcInventory pc, DriverStepKind kind) => DriverGuide.Build(pc).Single(s => s.Kind == kind);

    [Fact]
    public void Reference_PC_has_maker_drivers_and_points_to_official_pages()
    {
        var steps = DriverGuide.Build(Reference);
        Assert.Equal([DriverStepKind.WindowsUpdate, DriverStepKind.Chipset, DriverStepKind.Audio, DriverStepKind.Video, DriverStepKind.RealtekConsole], steps.Select(s => s.Kind));
        Assert.Equal(CheckState.NotVerified, Step(Reference, DriverStepKind.WindowsUpdate).Check.State);
        Assert.Equal(CheckState.NotVerified, Step(Reference, DriverStepKind.Chipset).Check.State);
        Assert.Equal([DriverGuide.Gigabyte, DriverGuide.AmdDrivers], Step(Reference, DriverStepKind.Chipset).Links);
        var audio = Step(Reference, DriverStepKind.Audio);
        Assert.Equal(CheckState.Ok, audio.Check.State);
        Assert.Equal("6.0.9971.1", audio.Found!.Version); // the Realtek codec, not the NVIDIA HDMI audio listed first
        Assert.Equal([DriverGuide.NvidiaDrivers], Step(Reference, DriverStepKind.Video).Links);
        Assert.Equal(CheckState.Ok, Step(Reference, DriverStepKind.RealtekConsole).Check.State);
        Assert.All(steps.SelectMany(s => s.Links), l => Assert.True(l.Url.StartsWith("https://", StringComparison.Ordinal) || l.Url == DriverGuide.WindowsUpdateUri));
    }

    [Fact]
    public void Generic_Windows_drivers_and_a_missing_console_are_warnings()
    {
        var pc = Reference with
        {
            BoardMaker = "Micro-Star International Co., Ltd.", CpuMaker = "GenuineIntel", RealtekConsoleInstalled = false,
            Video = [new("Microsoft Basic Display Adapter", "Microsoft", "10.0.26100.1", null, "")],
            Audio = [new("High Definition Audio Device", "Microsoft", "10.0.26100.1", null, @"HDAUDIO\FUNC_01&VEN_10EC&DEV_0897")],
        };
        Assert.Equal(CheckResult.Warning("generic-windows-driver"), Step(pc, DriverStepKind.Audio).Check);
        Assert.Equal([DriverGuide.Msi], Step(pc, DriverStepKind.Audio).Links);
        Assert.Equal(CheckResult.Warning("generic-windows-driver"), Step(pc, DriverStepKind.Video).Check);
        Assert.Equal(3, Step(pc, DriverStepKind.Video).Links.Count); // maker unknown: the three official pages
        Assert.Equal([DriverGuide.Msi, DriverGuide.IntelAssistant], Step(pc, DriverStepKind.Chipset).Links);
        Assert.Equal(CheckResult.Warning("console-missing"), Step(pc, DriverStepKind.RealtekConsole).Check);
    }

    [Fact]
    public void Nothing_read_is_not_verified_never_ok()
    {
        var empty = new PcInventory(null, null, null, null, null, [], [], false);
        Assert.All(DriverGuide.Build(empty), s => Assert.Equal(CheckState.NotVerified, s.Check.State));
        Assert.Null(DriverGuide.BoardSupport("Some Unknown Maker"));
    }

    [Theory]
    [InlineData("pt-BR", "Suporte Gigabyte", "Gigabyte A520M K V2")]
    [InlineData("en-US", "Gigabyte support", "Gigabyte A520M K V2")]
    public void View_model_builds_every_text_in_both_languages(string language, string boardLink, string board)
    {
        var vm = new DriversViewModel(new FakePcInventoryReader(), new InlineDispatcher(), new TextCatalog(language), new NullLog());
        vm.Fill(Reference);
        Assert.Equal(board, vm.Facts[0].Value);
        Assert.Equal("AMD", vm.Facts[1].Value);
        Assert.Equal(5, vm.Steps.Count);
        Assert.Equal(boardLink, vm.Steps[1].Links[0].Label);
        Assert.All(vm.Steps, s => Assert.False(string.IsNullOrWhiteSpace(s.Title)));
        Assert.Equal(3, vm.HelpLinks.Count);
        Assert.Equal(4, vm.SafetyTips.Count);
        // Every reason the guide can give has a text (a missing key would close the app).
        var text = new TextCatalog(language);
        foreach (var (kind, reason) in new[] { ("WindowsUpdate", "windows-update-not-read"), ("Chipset", "chipset-not-read"), ("Audio", "generic-windows-driver"),
            ("Audio", "no-onboard-audio"), ("Video", "generic-windows-driver"), ("Video", "no-video-read"), ("RealtekConsole", "console-missing"), ("RealtekConsole", "no-realtek") })
            Assert.False(string.IsNullOrWhiteSpace(text[$"Drivers_{kind}_{reason}"]));
    }

    private sealed class InlineDispatcher : IUiDispatcher { public bool Post(Action action) { action(); return true; } }
    private sealed class NullLog : IAppLog { public void Info(string message) { } public void Warning(string message, Exception? exception = null) { } }
}
