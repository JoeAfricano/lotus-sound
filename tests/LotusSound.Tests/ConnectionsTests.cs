using LotusSound.Core.Abstractions;
using LotusSound.Core.Audio;
using LotusSound.Core.Connections;
using LotusSound.Core.Localization;
using LotusSound.Core.ViewModels;
using LotusSound.Infrastructure.Data;

namespace LotusSound.Tests;

public class ConnectionClassifierTests
{
    private static IReadOnlyList<PhysicalJack> ReferenceJacks() =>
        ConnectionClassifier.PhysicalJacks(AudioInterpreter.Interpret(AudioInterpreterTests.ReferencePc(), DateTimeOffset.Now));

    private static PhysicalJack Rear(string hex) => ReferenceJacks().Single(j => j.Location == JackLocation.Rear && j.ColorHex == hex);

    [Fact]
    public void Reference_PC_case_jacks_are_identified_by_content()
    {
        var jacks = ReferenceJacks();
        Assert.Equal(3, jacks.Count); // rear green, rear blue, front green; HDMI and Steam are not case jacks
        Assert.Equal(JackLocation.Rear, jacks[0].Location);
        var blue = Rear("#0000FF");
        Assert.Equal("hdaudio#func_01&ven_10ec&dev_0897&subsys_1458a194&rev_1005#5&2d73551f&0&0001|Rear|#0000FF|0", blue.Key);
        Assert.True(blue.IsRealtek);
        Assert.Equal(ReferenceJacks().Select(j => j.Key), jacks.Select(j => j.Key)); // stable between reads
    }

    [Fact]
    public void Speakers_on_blue_and_headphones_on_green_is_case_B()
    {
        var plan = ConnectionClassifier.Classify(ReferenceJacks(), new Dictionary<string, DeviceRole>
        {
            [Rear("#0000FF").Key] = DeviceRole.Speakers,
            [Rear("#00FF00").Key] = DeviceRole.Headphones,
        });
        Assert.Equal(ConnectionCase.SameDevice, plan.Case);
        Assert.True(plan.IsRealtekSameDevice);
        Assert.All(plan.Jacks.Where(j => j.Role is not null), j => Assert.Equal(Core.Domain.CheckState.Ok, j.Check.State));
    }

    [Fact]
    public void Headphones_on_the_front_panel_is_case_A()
    {
        var front = ReferenceJacks().Single(j => j.Location == JackLocation.Front);
        var plan = ConnectionClassifier.Classify(ReferenceJacks(), new Dictionary<string, DeviceRole>
        {
            [Rear("#0000FF").Key] = DeviceRole.Speakers,
            [front.Key] = DeviceRole.Headset,
        });
        Assert.Equal(ConnectionCase.SeparateDevices, plan.Case);
        // The front jack reports nothing plugged in: a warning, never a block (sensors can lie).
        Assert.Equal(Core.Domain.CheckState.Warning, plan.Jacks.Single(j => j.Key == front.Key).Check.State);
    }

    [Fact]
    public void Only_one_answer_is_incomplete_and_nothing_on_a_plugged_jack_warns()
    {
        var plan = ConnectionClassifier.Classify(ReferenceJacks(), new Dictionary<string, DeviceRole> { [Rear("#00FF00").Key] = DeviceRole.Nothing });
        Assert.Equal(ConnectionCase.Incomplete, plan.Case);
        Assert.Equal(Core.Domain.CheckState.Warning, plan.Jacks.Single(j => j.Key == Rear("#00FF00").Key).Check.State);
    }

    [Fact]
    public void Without_jack_information_the_chosen_layout_is_case_C_and_never_verified()
    {
        var slots = PanelLayouts.Slots(PanelLayouts.Three);
        var plan = ConnectionClassifier.Classify(slots, new Dictionary<string, DeviceRole> { [slots[0].Key] = DeviceRole.Speakers, [slots[1].Key] = DeviceRole.Headphones });
        Assert.Equal(ConnectionCase.NoDetection, plan.Case);
        Assert.All(plan.Jacks, j => Assert.Equal(Core.Domain.CheckState.NotVerified, j.Check.State));
        Assert.Equal(7, PanelLayouts.Slots(PanelLayouts.SixOptical).Count);
    }

    [Theory]
    [InlineData(@"{2}.\\?\hdaudio#func_01&ven_10ec&dev_0897#5&2d&0&0001#{6994ad04-93ef-11d0-a3cc-00a0c9223196}\singlelineouttopo", "hdaudio#func_01&ven_10ec&dev_0897#5&2d&0&0001")]
    [InlineData(null, "unknown")]
    public void Adapter_key_drops_the_filter_name(string? id, string expected) => Assert.Equal(expected, ConnectionClassifier.AdapterKey(id));
}

public class ConnectionsViewModelTests
{
    private sealed class Reader(Func<RawSnapshot> read) : IAudioEndpointReader { public Task<RawSnapshot> ReadAsync(CancellationToken c) => Task.FromResult(read()); }
    private sealed class NoChanges : IAudioChangeSource { public event EventHandler? Changed { add { } remove { } } public void Start() { } public void Stop() { } }
    private sealed class Inline : IUiDispatcher { public bool Post(Action action) { action(); return true; } }
    private sealed class Quiet : IAppLog { public void Info(string m) { } public void Warning(string m, Exception? e = null) { } }

    private static SqlitePortDeclarationStore NewStore() =>
        new(new SqliteDatabase(Path.Combine(Path.GetTempPath(), "lotussound-tests", Guid.NewGuid() + ".db")));

    private static ConnectionsViewModel Create(IPortDeclarationStore store, Func<RawSnapshot>? read = null) =>
        new(new Reader(read ?? AudioInterpreterTests.ReferencePc), new NoChanges(), new Inline(), new TextCatalog("pt-BR"), new Quiet(), store);

    [Fact]
    public async Task Declaring_blue_speakers_and_green_headphones_explains_case_B_and_is_saved()
    {
        var store = NewStore();
        var vm = Create(store);
        await vm.RefreshAsync();
        Assert.Equal("Falta pouco", vm.CaseTitle);
        var blue = vm.Slots.Single(s => s.ColorName == "Azul");
        var green = vm.Slots.Single(s => s.ColorName == "Verde" && s.SideText == "Traseiro");
        blue.RoleIndex = 1;  // Caixa
        green.RoleIndex = 2; // Fone
        Assert.Equal(ConnectionCase.SameDevice, vm.Case);
        Assert.Contains("Lotus Sound", vm.CaseExplanation);
        Assert.DoesNotContain("Realtek", vm.CaseExplanation + vm.NextStep);
        Assert.Equal("Warning", vm.CaseState);
        vm.SetSwitchReady(true);
        Assert.Equal("Troca pronta", vm.CaseTitle);
        Assert.Equal("Ok", vm.CaseState);
        Assert.Equal("", vm.NextStep);
        vm.SetSwitchReady(false);
        Assert.Equal("Configurado · detectado", green.CheckText);

        var reopened = Create(store); await reopened.RefreshAsync();
        Assert.Equal(ConnectionCase.SameDevice, reopened.Case);
        Assert.Equal(2, reopened.Slots.Single(s => s.Key == green.Key).RoleIndex);
    }

    [Fact]
    public async Task Undo_takes_back_only_the_last_answer()
    {
        var vm = Create(NewStore()); await vm.RefreshAsync();
        var blue = vm.Slots.Single(s => s.ColorName == "Azul");
        blue.RoleIndex = 1; blue.RoleIndex = 4; // Caixa, then Nada
        Assert.True(vm.CanUndo);
        vm.Undo();
        Assert.Equal(1, blue.RoleIndex);
        Assert.False(vm.CanUndo);
    }

    [Fact]
    public async Task A_list_without_items_never_erases_an_answer()
    {
        var vm = Create(NewStore()); await vm.RefreshAsync();
        var blue = vm.Slots.Single(s => s.ColorName == "Azul");
        blue.RoleIndex = 1;
        blue.RoleIndex = -1;
        Assert.Equal(1, blue.RoleIndex);
    }

    [Fact]
    public async Task No_jack_information_offers_the_panel_layouts()
    {
        var raw = new RawSnapshot([new RawEndpoint("id", "Fone USB", "USB Audio", null, 1, 3, null, "0x80004002")], "id", "id");
        var vm = Create(NewStore(), () => raw); await vm.RefreshAsync();
        Assert.True(vm.ShowLayoutPicker);
        Assert.Equal(3, vm.Slots.Count);
        vm.LayoutIndex = 1;
        Assert.Equal(6, vm.Slots.Count);
        Assert.Equal(ConnectionCase.NoDetection, vm.Case);
    }

    /// <summary>After the format: blue is line in (a recording device), green is the only output. Blue must still be listed.</summary>
    private static RawSnapshot BlueAsInput()
    {
        var reference = AudioInterpreterTests.ReferencePc();
        var realtek = reference.Endpoints.Single(e => e.Id.Contains("21197cf4"));
        var green = realtek.Jacks!.Single(j => j.Color == 0x00FF00);
        var input = realtek with { Id = "{0.0.1.00000000}.{line-in}", Name = "Entrada", State = 1,
            Jacks = [green with { Color = 0x0000FF }, green with { Color = 0xFF00FF }] };
        return reference with
        {
            Endpoints = reference.Endpoints.Select(e => e == realtek ? e with { Jacks = [green] } : e).ToList(),
            Inputs = [input],
        };
    }

    [Fact]
    public async Task A_rear_jack_used_as_input_now_is_listed_and_counts_as_the_same_device()
    {
        var vm = Create(NewStore(), BlueAsInput);
        await vm.RefreshAsync();
        var blue = vm.Slots.Single(s => s.ColorName == "Azul");
        Assert.Contains("Agora como entrada", blue.PlugText);
        Assert.False(vm.Slots.Single(s => s.ColorName == "Rosa").IsEditable); // microphone: gray, for a later version
        Assert.Equal("#808080", vm.Slots.Single(s => s.ColorName == "Rosa").ColorHex);
        blue.RoleIndex = 1;                                                        // Caixa
        vm.Slots.Single(s => s.ColorName == "Verde" && s.SideText == "Traseiro").RoleIndex = 2; // Fone
        Assert.Equal(ConnectionCase.SameDevice, vm.Case);
        Assert.Equal("#0000FF", vm.DeclaredColor(DeviceRole.Speakers));
        Assert.Equal("#00FF00", vm.DeclaredColor(DeviceRole.Headphones));
        Assert.Equal("Caixa no azul", vm.Summary(DeviceRole.Speakers));
        Assert.Equal("Fone no verde", vm.Summary(DeviceRole.Headphones));
    }
}
