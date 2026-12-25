using CommunityToolkit.Mvvm.ComponentModel;
using LotusSound.Core.Abstractions;
using LotusSound.Core.Domain;
using LotusSound.Core.Localization;
using LotusSound.Core.QuickSwitch;

namespace LotusSound.Core.ViewModels;

/// <summary>
/// Configurações (first real part, M5): Modo bandeja and the confirmation sound. Tray mode is off until the user turns it on
/// (master prompt 7.3); the page says what keeps running while it is on.
/// </summary>
public sealed class SettingsViewModel : ObservableObject
{
    public const string TrayKey = "tray.enabled", SoundKey = "quickswitch.sound";
    private readonly ISettingsStore store;
    private readonly ITextCatalog text;
    private readonly QuickSwitchService quick;
    private readonly IStartupRegistration startup;
    private readonly OutputLockService outputLock;
    private bool trayEnabled, soundEnabled, startEnabled, lockEnabled;
    private int hotkeyIndex;
    private string startText = "", lockText = "";
    private string hotkeyState = nameof(CheckState.NotVerified), hotkeyText = "";

    public SettingsViewModel(ISettingsStore store, ITextCatalog text, QuickSwitchService quick, IStartupRegistration startup, OutputLockService outputLock)
    {
        this.store = store; this.text = text; this.quick = quick; this.startup = startup; this.outputLock = outputLock;
        hotkeyIndex = Math.Max(0, Hotkeys.All.ToList().IndexOf(Hotkeys.Find(store.Get(Hotkeys.SettingKey))));
        startEnabled = startup.IsEnabled;
        lockEnabled = outputLock.IsEnabled;
        UpdateLockText();
        trayEnabled = store.Get(TrayKey) != "0"; // on by default since 19/12/2026 (owner: closing the window should keep the app in the tray)
        soundEnabled = store.Get(SoundKey) != "0";
        quick.PlaySound = soundEnabled;
        hotkeyText = text["Settings_Hotkey_Off"];
    }

    /// <summary>Raised when the user turns tray mode on or off; the window creates or removes the icon and the hotkey.</summary>
    public event EventHandler? TrayModeChanged;

    /// <summary>Raised when the user picks another shortcut; the window registers it again.</summary>
    public event EventHandler? HotkeyChanged;

    public string Heading => text["Settings_Heading"];
    public string TabGeneral => text["Settings_Tab_General"];
    public string TabAutomation => text["Settings_Tab_Automation"];
    public string TabUpdates => text["Settings_Tab_Updates"];
    public string TabSafety => text["Settings_Tab_Safety"];
    public string Tagline => text["Settings_Tagline"];
    public string TrayTitle => text["Settings_Tray_Title"];
    public string TrayEffect => text["Settings_Tray_Effect"];
    public string TrayRuns => text["Settings_Tray_Runs"];
    public string TrayHow => text["Settings_Tray_How"];
    public string SoundTitle => text["Settings_Sound_Title"];
    public string SoundEffect => text["Settings_Sound_Effect"];
    public string HotkeyLabel => text["Settings_Hotkey_Label"];
    public string OnLabel => text["Settings_On"];
    public string OffLabel => text["Settings_Off"];
    public string StartTitle => text["Settings_Start_Title"];
    public string StartEffect => text["Settings_Start_Effect"];
    public string LockTitle => text["Settings_Lock_Title"];
    public string LockEffect => text["Settings_Lock_Effect"];
    public string HotkeyPick => text["Settings_Hotkey_Pick"];
    public IReadOnlyList<string> HotkeyOptions { get; } = Hotkeys.All.Select(h => h.Label).ToList();
    public HotkeyOption Hotkey => Hotkeys.All[hotkeyIndex];
    public string StartText { get => startText; private set => SetProperty(ref startText, value); }
    public string LockText { get => lockText; private set => SetProperty(ref lockText, value); }

    public int HotkeyIndex
    {
        get => hotkeyIndex;
        set
        {
            if (value < 0 || value >= Hotkeys.All.Count || !SetProperty(ref hotkeyIndex, value)) return;
            store.Set(Hotkeys.SettingKey, Hotkey.Id);
            OnPropertyChanged(nameof(Hotkey));
            HotkeyChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Iniciar com o Windows: written, then read back; if Windows did not take it, the switch goes back and says so.</summary>
    public bool StartEnabled
    {
        get => startEnabled;
        set
        {
            if (value == startEnabled) return;
            var ok = startup.SetEnabled(value);
            startEnabled = startup.IsEnabled;
            StartText = ok ? "" : text["Settings_Start_Failed"];
            OnPropertyChanged();
        }
    }

    /// <summary>Travar saída padrão: locks the device that is the default right now.</summary>
    public bool LockEnabled
    {
        get => lockEnabled;
        set
        {
            if (value == lockEnabled) return;
            lockEnabled = value;
            OnPropertyChanged();
            _ = ApplyLockAsync(value);
        }
    }

    private async Task ApplyLockAsync(bool value)
    {
        var ok = await outputLock.SetEnabledAsync(value, CancellationToken.None);
        if (!ok) { lockEnabled = false; OnPropertyChanged(nameof(LockEnabled)); }
        UpdateLockText(ok ? null : "Settings_Lock_NoDefault");
    }

    public void UpdateLockText(string? problem = null) =>
        LockText = problem is not null ? text[problem]
            : !outputLock.IsEnabled ? text["Settings_Lock_Off"]
            : outputLock.GaveUp ? string.Format(text["Settings_Lock_GaveUp"], outputLock.LockedName)
            : string.Format(text["Settings_Lock_On"], outputLock.LockedName, outputLock.Count);

    public bool TrayEnabled
    {
        get => trayEnabled;
        set
        {
            if (!SetProperty(ref trayEnabled, value)) return;
            store.Set(TrayKey, value ? "1" : "0");
            TrayModeChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public bool SoundEnabled
    {
        get => soundEnabled;
        set { if (SetProperty(ref soundEnabled, value)) { store.Set(SoundKey, value ? "1" : "0"); quick.PlaySound = value; } }
    }

    public string HotkeyState { get => hotkeyState; private set => SetProperty(ref hotkeyState, value); }
    public string HotkeyText { get => hotkeyText; private set => SetProperty(ref hotkeyText, value); }

    /// <summary>The window tells whether Windows accepted Ctrl+Alt+F12 (another program may own it).</summary>
    public void ReportHotkey(bool? registered)
    {
        (HotkeyState, HotkeyText) = registered switch
        {
            true => (nameof(CheckState.Ok), text["Settings_Hotkey_Ok"]),
            false => (nameof(CheckState.Warning), text["Settings_Hotkey_Taken"]),
            null => (nameof(CheckState.NotVerified), text["Settings_Hotkey_Off"]),
        };
    }
}
