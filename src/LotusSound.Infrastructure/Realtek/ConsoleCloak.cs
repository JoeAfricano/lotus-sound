using System.Runtime.InteropServices;
using Serilog;

namespace LotusSound.Infrastructure.Realtek;

/// <summary>
/// Keeps the Realtek Audio Console invisible while Lotus Sound drives it: fully transparent, clicks pass through, no taskbar
/// button, and the window that had the focus (often a game) gets it back. Nothing is minimized, because a minimized console is
/// suspended by Windows and shows no pages to UI Automation. Dispose puts the window's own style back.
/// </summary>
internal sealed class ConsoleCloak : IDisposable
{
    private const int ExStyle = -20, Layered = 0x80000, Transparent = 0x20;
    private const uint Alpha = 0x2;
    private readonly nint window;
    private readonly int oldStyle;
    private readonly nint previousFocus;

    private ConsoleCloak(nint window, int oldStyle, nint previousFocus)
    {
        this.window = window; this.oldStyle = oldStyle; this.previousFocus = previousFocus;
    }

    public const string FrameClass = "ApplicationFrameWindow";

    /// <summary>The console's top-level window, found by class and title (fast enough to poll every 15 ms).</summary>
    public static nint Find(string title) => FindWindow(FrameClass, title);

    public static ConsoleCloak? Hide(nint window, nint previousFocus)
    {
        if (window == 0) return null;
        var old = GetWindowLong(window, ExStyle);
        SetWindowLong(window, ExStyle, old | Layered | Transparent);
        if (!SetLayeredWindowAttributes(window, 0, 0, Alpha)) { SetWindowLong(window, ExStyle, old); Log.Warning("Realtek console could not be hidden"); return null; }
        try { var taskbar = (ITaskbarList)new TaskbarList(); taskbar.HrInit(); taskbar.DeleteTab(window); }
        catch (Exception ex) { Log.Debug(ex, "Taskbar button of the Realtek console stays"); }
        GiveFocusBack(window, previousFocus);
        return new ConsoleCloak(window, old, previousFocus);
    }

    public static nint Foreground() => GetForegroundWindow();

    /// <summary>A console left hidden by an earlier run (transparent and click-through): it is ours to close, the user cannot see it.</summary>
    public static bool IsLeftover(nint window) => window != 0 && (GetWindowLong(window, ExStyle) & (Layered | Transparent)) == (Layered | Transparent);

    /// <summary>Asks the window to close (WM_CLOSE) and waits until it is gone. Works on a hidden console, which UI Automation may not list.</summary>
    public static bool CloseWindow(nint window, TimeSpan timeout)
    {
        if (window == 0) return true;
        PostMessage(window, 0x0010, 0, 0);
        var until = DateTime.UtcNow + timeout;
        while (IsWindow(window) && DateTime.UtcNow < until) Thread.Sleep(50);
        return !IsWindow(window);
    }

    /// <summary>The console takes the focus when it opens; the program the user was in (a game, for example) gets it back.</summary>
    public void RestoreFocus() => GiveFocusBack(window, previousFocus);

    private static void GiveFocusBack(nint console, nint previous)
    {
        if (previous == 0 || previous == console) return;
        for (var i = 0; i < 10 && GetForegroundWindow() != previous; i++)
        {
            SetForegroundWindow(previous);
            Thread.Sleep(30);
        }
    }

    public void Dispose()
    {
        SetWindowLong(window, ExStyle, oldStyle);
        try { var taskbar = (ITaskbarList)new TaskbarList(); taskbar.HrInit(); taskbar.AddTab(window); }
        catch (Exception) { /* the window closes anyway or Windows adds it back */ }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint FindWindow(string? className, string? title);
    [DllImport("user32.dll")] private static extern int GetWindowLong(nint hwnd, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(nint hwnd, int index, int value);
    [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(nint hwnd, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool PostMessage(nint hwnd, uint msg, nint w, nint l);
    [DllImport("user32.dll")] private static extern bool IsWindow(nint hwnd);

    [ComImport, Guid("56FDF342-FD6D-11d0-958A-006097C9A090"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ITaskbarList
    {
        void HrInit();
        void AddTab(nint hwnd);
        void DeleteTab(nint hwnd);
        void ActivateTab(nint hwnd);
        void SetActiveAlt(nint hwnd);
    }

    [ComImport, Guid("56FDF344-FD6D-11d0-958A-006097C9A090")]
    private class TaskbarList { }
}
