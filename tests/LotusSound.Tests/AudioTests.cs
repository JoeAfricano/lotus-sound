using System.Text.Json;
using LotusSound.Core.Abstractions;
using LotusSound.Core.Audio;
using LotusSound.Core.Localization;
using LotusSound.Core.ViewModels;

namespace LotusSound.Tests;

public class AudioInterpreterTests
{
    // What Windows reported on the reference PC (Realtek onboard, rear panel only), read on 19/12/2026.
    public static RawSnapshot ReferencePc() =>
        JsonSerializer.Deserialize<RawSnapshot>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "reference-pc-snapshot.json")))!;

    [Fact]
    public void Reference_PC_has_blue_and_green_rear_jacks_on_the_same_Realtek_output()
    {
        var snapshot = AudioInterpreter.Interpret(ReferencePc(), DateTimeOffset.Now);
        var speakers = snapshot.Default!;
        Assert.True(speakers.IsRealtek);
        Assert.Equal(EndpointState.Active, speakers.State);
        Assert.Equal(["#00FF00", "#0000FF"], speakers.Jacks.Select(j => j.ColorHex));
        Assert.All(speakers.Jacks, j =>
        {
            Assert.Equal(JackLocation.Rear, j.Location);
            Assert.Equal(JackConnector.Mini35, j.Connector);
            Assert.True(j.HasPresenceDetection);
            Assert.Equal(PlugState.Plugged, j.Plug);
            Assert.Equal(2, j.Channels);
        });
        Assert.Empty(snapshot.Anomalies);
    }

    [Fact]
    public void Front_panel_and_HDMI_are_told_apart_and_drivers_without_jacks_are_not_invented()
    {
        var snapshot = AudioInterpreter.Interpret(ReferencePc(), DateTimeOffset.Now);
        var front = snapshot.Endpoints.Single(e => e.Name.StartsWith("Realtek HD Audio 2nd output"));
        Assert.Equal(JackLocation.Front, front.Jacks.Single().Location);
        Assert.Equal(PlugState.Empty, front.Jacks.Single().Plug);
        Assert.All(snapshot.Endpoints.Where(e => e.AdapterName!.StartsWith("NVIDIA")), e => Assert.Equal(JackLocation.Other, e.Jacks.Single().Location));
        var steam = snapshot.Endpoints.First(e => e.AdapterName == "Steam Streaming Speakers");
        Assert.False(steam.JacksAvailable);
        Assert.Empty(steam.Jacks);
    }

    [Fact]
    public void Without_presence_detection_plugged_is_not_verified()
    {
        var jack = AudioInterpreter.Jack(new RawJack(3, 0x00FF00, 1, 1, 0, 0, IsConnected: true, Capabilities: 0), "x", []);
        Assert.Equal(PlugState.Unknown, jack.Plug);
        var old = AudioInterpreter.Jack(new RawJack(3, 0x00FF00, 1, 1, 0, 0, IsConnected: true, Capabilities: null), "x", []);
        Assert.Equal(PlugState.Unknown, old.Plug);
    }

    [Fact]
    public void Impossible_readings_are_ignored_and_listed()
    {
        var anomalies = new List<string>();
        var jack = AudioInterpreter.Jack(new RawJack(3, 0xFF00FF00, 99, 42, 0, 0, true, 1), "x", anomalies);
        Assert.False(jack.HasColor);
        Assert.Equal(JackLocation.Unknown, jack.Location);
        Assert.Equal(JackConnector.Unknown, jack.Connector);
        Assert.Equal(3, anomalies.Count);
        Assert.Equal(EndpointState.Unknown, AudioInterpreter.State(77, "x", anomalies));
    }

    [Theory]
    [InlineData("#00FF00", "Color_Green")]
    [InlineData("#0000FF", "Color_Blue")]
    [InlineData("#FF80C0", "Color_Pink")]
    [InlineData("#000000", "Color_Unknown")]
    public void Jack_colors_get_plain_names(string hex, string key) =>
        Assert.Equal(key, JackColors.TextKey(hex, hex != "#000000"));
}

public class HomeViewModelTests
{
    private sealed class Reader(Func<RawSnapshot> read) : IAudioEndpointReader
    {
        public int Reads;
        public Task<RawSnapshot> ReadAsync(CancellationToken cancellation) { Reads++; return Task.FromResult(read()); }
    }
    private sealed class Changes : IAudioChangeSource
    {
        public bool Running;
        public event EventHandler? Changed;
        public void Start() => Running = true;
        public void Stop() => Running = false;
        public bool HasListeners => Changed is not null;
        public void Raise() => Changed?.Invoke(this, EventArgs.Empty);
    }
    private sealed class Inline : IUiDispatcher { public bool Post(Action action) { action(); return true; } }
    private sealed class Log : IAppLog
    {
        public List<string> Warnings = [];
        public void Info(string message) { }
        public void Warning(string message, Exception? exception = null) => Warnings.Add(message);
    }

    private static HomeViewModel Create(IAudioEndpointReader reader, Changes changes, Log? log = null) =>
        new(reader, changes, new Inline(), new TextCatalog("pt-BR"), log ?? new Log(), TimeProvider.System);

    [Fact]
    public async Task Shows_the_rear_panel_and_current_output_of_the_reference_PC()
    {
        var vm = Create(new Reader(AudioInterpreterTests.ReferencePc), new Changes());
        await vm.RefreshAsync();
        Assert.Equal("Alto-falantes (Realtek(R) Audio)", vm.CurrentOutputName);
        Assert.Equal(["Verde", "Azul"], vm.RearJacks.Select(j => j.ColorName));
        Assert.All(vm.RearJacks, j => Assert.True(j.IsPlugged));
        Assert.True(vm.HasFront);
        Assert.Same(vm.RearJacks, vm.VisibleJacks);
        vm.ShowFront = true;
        Assert.Same(vm.FrontJacks, vm.VisibleJacks);
        Assert.Equal("Vazio", vm.FrontJacks.Single().PlugText);
        Assert.DoesNotContain(vm.Outputs, o => o.Name.StartsWith("NVIDIA")); // absent HDMI outputs stay out of the way
        Assert.True(vm.Outputs[0].IsDefault);
    }

    [Fact]
    public async Task A_failed_read_shows_not_verified_and_invents_nothing()
    {
        var log = new Log();
        var vm = Create(new Reader(() => throw new InvalidOperationException("COM")), new Changes(), log);
        await vm.RefreshAsync();
        Assert.True(vm.HasProblem);
        Assert.Equal("NÃO VERIFICADO", vm.StatusText);
        Assert.Empty(vm.RearJacks);
        Assert.Single(log.Warnings);
    }

    [Fact]
    public async Task Listens_to_Windows_only_while_the_screen_is_shown()
    {
        var reader = new Reader(AudioInterpreterTests.ReferencePc); var changes = new Changes();
        var vm = Create(reader, changes);
        vm.Activate();
        Assert.True(changes.Running); Assert.True(changes.HasListeners);
        await Task.Delay(50);
        var before = reader.Reads;
        changes.Raise(); await Task.Delay(50);
        Assert.True(reader.Reads > before);
        vm.Deactivate();
        Assert.False(changes.Running); Assert.False(changes.HasListeners);
    }

    [Fact]
    public async Task A_driver_without_jack_information_gets_a_plain_note()
    {
        var raw = new RawSnapshot([new RawEndpoint("id", "Fone USB", "USB Audio", null, 1, 3, null, "0x80004002")], "id", "id");
        var vm = Create(new Reader(() => raw), new Changes());
        await vm.RefreshAsync();
        Assert.True(vm.HasPanelNote);
        Assert.Empty(vm.RearJacks);
        Assert.Equal("Fone USB", vm.CurrentOutputName);
    }
}
