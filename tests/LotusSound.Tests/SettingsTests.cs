using LotusSound.Core.Abstractions;
using LotusSound.Core.Audio;
using LotusSound.Core.Journal;
using LotusSound.Core.Localization;
using LotusSound.Core.QuickSwitch;
using LotusSound.Core.Realtek;
using LotusSound.Core.ViewModels;

namespace LotusSound.Tests;

public class SettingsTests
{
    private sealed class MemorySettings : ISettingsStore
    {
        public readonly Dictionary<string, string> Values = [];
        public string? Get(string key) => Values.GetValueOrDefault(key);
        public void Set(string key, string value) => Values[key] = value;
    }

    private sealed class Nothing : IAudioEndpointReader, IDefaultOutputSetter, IConfirmationSound, IRealtekConsole, IRealtekDeviceReader, ILearnedRetaskStore
    {
        public bool IsAvailable => false;
        public bool IsInstalled => false;
        public Task<RawSnapshot> ReadAsync(CancellationToken c) => Task.FromResult(new RawSnapshot([], null, null));
        public Task<bool> SetDefaultAsync(string id, CancellationToken c) => Task.FromResult(false);
        public void Play() { }
        public bool TryOpen() => false;
        public bool IsOpen => false;
        public void Close() { }
        public Task<(ConsolePage? Page, ConsoleProblem Problem)> ReadJackPageAsync(CancellationToken c) => Task.FromResult<(ConsolePage?, ConsoleProblem)>((null, ConsoleProblem.NotInstalled));
        public Task<ConsoleRead> ReadOpenPageAsync(CancellationToken c) => Task.FromResult(new ConsoleRead(null, ConsoleProblem.NotInstalled));
        public Task<ConsoleProblem> ApplyAsync(string p, IReadOnlyList<ConsoleChoice> ch, CancellationToken c) => Task.FromResult(ConsoleProblem.NotInstalled);
        public RealtekDevice? Find(string? a) => null;
        public LearnedRetask? Load() => null;
        public void Save(LearnedRetask l) { }
        public void Clear() { }
    }

    private static SettingsViewModel Make(MemorySettings store, string language, out QuickSwitchService quick)
    {
        var n = new Nothing(); var journal = new OperationJournal(new MemoryStore(), TimeProvider.System);
        quick = new QuickSwitchService(n, n, new RetaskService(n, n, n, n, journal, TimeProvider.System), n, journal, TimeProvider.System);
        return new SettingsViewModel(store, new TextCatalog(language), quick);
    }

    [Theory]
    [InlineData("pt-BR", "Modo bandeja")]
    [InlineData("en-US", "Tray mode")]
    public void Tray_is_off_and_the_sound_on_until_the_user_changes_them(string language, string title)
    {
        var store = new MemorySettings();
        var vm = Make(store, language, out var quick);
        Assert.Equal(title, vm.TrayTitle);
        Assert.False(vm.TrayEnabled);
        Assert.True(vm.SoundEnabled);
        Assert.True(quick.PlaySound);
        Assert.False(string.IsNullOrWhiteSpace(vm.TrayRuns + vm.MoreSoon + vm.HotkeyText));
        vm.ReportHotkey(true); vm.ReportHotkey(false);
        Assert.Equal("Warning", vm.HotkeyState);

        var changed = 0;
        vm.TrayModeChanged += (_, _) => changed++;
        vm.TrayEnabled = true; vm.SoundEnabled = false;
        Assert.Equal(1, changed);
        Assert.False(quick.PlaySound);
        var again = Make(store, language, out _);
        Assert.True(again.TrayEnabled);
        Assert.False(again.SoundEnabled);
    }
}
