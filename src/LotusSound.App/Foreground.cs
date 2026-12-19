using System.Runtime.InteropServices;

namespace LotusSound.App;

/// <summary>
/// Windows only lets the app the user just clicked take the foreground. A second launch (the shortcut) hands that right to the
/// running instance before asking it to show itself; otherwise its window comes back behind others or blinking in the taskbar.
/// </summary>
internal static class Foreground
{
    private const int AnyProcess = -1; // ASFW_ANY

    [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int processId);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);

    public static void AllowOthers() => AllowSetForegroundWindow(AnyProcess);

    public static void Bring(IntPtr window) => SetForegroundWindow(window);
}
