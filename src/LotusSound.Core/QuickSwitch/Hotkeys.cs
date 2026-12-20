namespace LotusSound.Core.QuickSwitch;

/// <summary>A global shortcut the user can pick for the quick switch (Win32 RegisterHotKey modifiers and virtual key).</summary>
public sealed record HotkeyOption(string Id, string Label, uint Modifiers, uint Key);

/// <summary>A short, fixed list: keys games rarely use, always with two modifiers so typing never fires them.</summary>
public static class Hotkeys
{
    public const string SettingKey = "hotkey";
    private const uint Alt = 0x1, Ctrl = 0x2, Shift = 0x4;

    public static readonly IReadOnlyList<HotkeyOption> All =
    [
        new("ctrl-alt-f12", "Ctrl + Alt + F12", Ctrl | Alt, 0x7B),
        new("ctrl-alt-f11", "Ctrl + Alt + F11", Ctrl | Alt, 0x7A),
        new("ctrl-alt-f10", "Ctrl + Alt + F10", Ctrl | Alt, 0x79),
        new("ctrl-alt-f9", "Ctrl + Alt + F9", Ctrl | Alt, 0x78),
        new("ctrl-shift-f12", "Ctrl + Shift + F12", Ctrl | Shift, 0x7B),
        new("ctrl-alt-s", "Ctrl + Alt + S", Ctrl | Alt, 0x53),
    ];

    public static HotkeyOption Default => All[0];

    public static HotkeyOption Find(string? id) => All.FirstOrDefault(h => h.Id == id) ?? Default;
}
