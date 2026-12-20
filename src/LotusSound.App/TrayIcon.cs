using System.Runtime.InteropServices;

namespace LotusSound.App;

/// <summary>One line of the tray menu. Id 0 with Enabled=false is a gray status line; Separator draws a line.</summary>
public sealed record TrayMenuItem(int Id, string Text, bool Checked = false, bool Enabled = true, bool Separator = false);

/// <summary>
/// Notification-area icon and the global hotkey, owned by a hidden message-only window (same pattern as Lotus's TrayIcon).
/// Exists only while Modo bandeja is on. Everything here waits for Windows messages: no timer, no polling.
/// Left click opens Lotus Sound; right click asks the window for the menu (built from a fresh read of the outputs).
/// </summary>
public sealed class TrayIcon : IDisposable
{
    public event EventHandler? Open, Hotkey, MenuRequested;
    private const uint WmUser = 0x0400, Callback = WmUser + 1, WmHotkey = 0x0312, WmLButtonUp = 0x0202, WmRButtonUp = 0x0205;
    private const int HotkeyId = 0x4C53; // "LS"
    // The shortcut comes from Configurações (default Ctrl+Alt+F12, master prompt 7.3). MOD_NOREPEAT: holding the keys switches once.
    private const uint ModNoRepeat = 0x4000;
    private delegate IntPtr WndProc(IntPtr h, uint m, IntPtr w, IntPtr l);
    private readonly WndProc proc;
    private readonly IntPtr hwnd;
    private NotifyIconData data;
    private bool added;
    private Point menuAt;
    public bool HotkeyRegistered { get; private set; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public uint cbSize; public IntPtr hWnd; public uint uID, uFlags, uCallbackMessage; public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szTip;
        public uint dwState, dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szInfo;
        public uint uVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string szInfoTitle;
        public uint dwInfoFlags; public Guid guidItem; public IntPtr hBalloonIcon;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WndClass { public uint cbSize, style; public IntPtr lpfnWndProc; public int cbClsExtra, cbWndExtra; public IntPtr hInstance, hIcon, hCursor, hbrBackground; public string? lpszMenuName; public string lpszClassName; public IntPtr hIconSm; }
    [StructLayout(LayoutKind.Sequential)] private struct Point { public int X, Y; }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern bool Shell_NotifyIconW(uint msg, ref NotifyIconData data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern ushort RegisterClassExW(ref WndClass c);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool UnregisterClassW(string cls, IntPtr inst);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateWindowExW(int ex, string cls, string title, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr p);
    [DllImport("user32.dll")] private static extern IntPtr DefWindowProcW(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint key);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32.dll")] private static extern IntPtr CreatePopupMenu();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool AppendMenuW(IntPtr menu, uint flags, UIntPtr id, string? text);
    [DllImport("user32.dll")] private static extern int TrackPopupMenu(IntPtr menu, uint flags, int x, int y, int r, IntPtr h, IntPtr rect);
    [DllImport("user32.dll")] private static extern bool DestroyMenu(IntPtr menu);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point p);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] private static extern bool PostMessageW(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr LoadImageW(IntPtr inst, string name, uint type, int cx, int cy, uint load);
    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr icon);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandleW(string? name);

    private readonly string className = "LotusSoundTray" + Environment.ProcessId;

    /// <summary>The user picked another shortcut in Configurações: free the old one, take the new one.</summary>
    public bool ChangeHotkey(LotusSound.Core.QuickSwitch.HotkeyOption hotkey)
    {
        if (HotkeyRegistered) UnregisterHotKey(hwnd, HotkeyId);
        return HotkeyRegistered = RegisterHotKey(hwnd, HotkeyId, hotkey.Modifiers | ModNoRepeat, hotkey.Key);
    }

    public TrayIcon(string tooltip, LotusSound.Core.QuickSwitch.HotkeyOption? hotkey)
    {
        proc = Handle;
        var inst = GetModuleHandleW(null);
        var wc = new WndClass { cbSize = (uint)Marshal.SizeOf<WndClass>(), lpfnWndProc = Marshal.GetFunctionPointerForDelegate(proc), hInstance = inst, lpszClassName = className };
        RegisterClassExW(ref wc);
        hwnd = CreateWindowExW(0, className, "Lotus Sound tray", 0, 0, 0, 0, 0, new IntPtr(-3), IntPtr.Zero, inst, IntPtr.Zero); // HWND_MESSAGE
        var ico = Path.Combine(AppContext.BaseDirectory, "Assets", "LotusSound.ico");
        data = new NotifyIconData
        {
            cbSize = (uint)Marshal.SizeOf<NotifyIconData>(), hWnd = hwnd, uID = 1, uFlags = 0x1 | 0x2 | 0x4, uCallbackMessage = Callback,
            hIcon = File.Exists(ico) ? LoadImageW(IntPtr.Zero, ico, 1, 32, 32, 0x10) : IntPtr.Zero, szTip = Trim(tooltip), szInfo = "", szInfoTitle = ""
        };
        if (hotkey is not null) HotkeyRegistered = RegisterHotKey(hwnd, HotkeyId, hotkey.Modifiers | ModNoRepeat, hotkey.Key);
        added = Shell_NotifyIconW(0, ref data); // NIM_ADD
    }

    /// <summary>Balloon next to the clock. Used for the first hide and for a failed switch, never for a success.</summary>
    public void Notify(string title, string text)
    {
        if (!added) return;
        var n = data; n.uFlags = 0x10; n.szInfoTitle = title.Length > 63 ? title[..63] : title; n.szInfo = text.Length > 255 ? text[..255] : text; n.dwInfoFlags = 0x1;
        Shell_NotifyIconW(1, ref n); // NIM_MODIFY
    }

    /// <summary>The tooltip: app name and, on a second line, the output in use.</summary>
    public void SetTooltip(string tip)
    {
        data.szTip = Trim(tip);
        var n = data; n.uFlags = 0x4;
        if (added) Shell_NotifyIconW(1, ref n);
    }

    /// <summary>Shows the menu where the user right-clicked and returns the chosen id (0 = nothing).</summary>
    public int ShowMenu(IReadOnlyList<TrayMenuItem> items)
    {
        var menu = CreatePopupMenu();
        try
        {
            foreach (var item in items)
            {
                if (item.Separator) { AppendMenuW(menu, 0x800, UIntPtr.Zero, null); continue; } // MF_SEPARATOR
                var flags = (item.Checked ? 0x8u : 0) | (item.Enabled ? 0 : 0x1u | 0x2u); // MF_CHECKED / MF_GRAYED | MF_DISABLED
                AppendMenuW(menu, flags, new UIntPtr((uint)item.Id), item.Text);
            }
            SetForegroundWindow(hwnd);
            var chosen = TrackPopupMenu(menu, 0x100 | 0x80, menuAt.X, menuAt.Y, 0, hwnd, IntPtr.Zero); // TPM_RETURNCMD | TPM_NONOTIFY
            PostMessageW(hwnd, 0, IntPtr.Zero, IntPtr.Zero); // WM_NULL: lets the menu close when the user clicks elsewhere
            return chosen;
        }
        finally { DestroyMenu(menu); }
    }

    private IntPtr Handle(IntPtr h, uint msg, IntPtr w, IntPtr l)
    {
        if (msg == WmHotkey && w.ToInt32() == HotkeyId) { Hotkey?.Invoke(this, EventArgs.Empty); return IntPtr.Zero; }
        if (msg == Callback)
        {
            var e = (uint)l.ToInt64() & 0xFFFF;
            if (e == WmLButtonUp) Open?.Invoke(this, EventArgs.Empty);
            else if (e == WmRButtonUp) { GetCursorPos(out menuAt); MenuRequested?.Invoke(this, EventArgs.Empty); }
            return IntPtr.Zero;
        }
        return DefWindowProcW(h, msg, w, l);
    }

    private static string Trim(string tip) => tip.Length > 127 ? tip[..127] : tip;

    public void Dispose()
    {
        if (added) { Shell_NotifyIconW(2, ref data); added = false; } // NIM_DELETE
        if (HotkeyRegistered) UnregisterHotKey(hwnd, HotkeyId);
        if (data.hIcon != IntPtr.Zero) DestroyIcon(data.hIcon);
        DestroyWindow(hwnd);
        UnregisterClassW(className, GetModuleHandleW(null));
    }
}
