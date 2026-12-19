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
    private bool trayEnabled, soundEnabled;
    private string hotkeyState = nameof(CheckState.NotVerified), hotkeyText = "";

    public SettingsViewModel(ISettingsStore store, ITextCatalog text, QuickSwitchService quick)
    {
        this.store = store; this.text = text; this.quick = quick;
        trayEnabled = store.Get(TrayKey) != "0"; // on by default since 19/12/2026 (owner: closing the window should keep the app in the tray)
        soundEnabled = store.Get(SoundKey) != "0";
        quick.PlaySound = soundEnabled;
        hotkeyText = text["Settings_Hotkey_Off"];
    }

    /// <summary>Raised when the user turns tray mode on or off; the window creates or removes the icon and the hotkey.</summary>
    public event EventHandler? TrayModeChanged;

    public string Heading => text["Settings_Heading"];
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
    public string MoreSoon => text["Settings_MoreSoon"];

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
