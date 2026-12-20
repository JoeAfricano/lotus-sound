using System.Diagnostics;
using System.Runtime.InteropServices;
using LotusSound.Core.Audio;
using LotusSound.Core.Automation;
using LotusSound.Core.ViewModels;
using Microsoft.UI.Dispatching;
using Serilog;

namespace LotusSound.App;

/// <summary>
/// Feeds the automation engine while it may run (switch on + tray mode on): Windows audio events (no polling), the foreground
/// window (WinEvent hook, no polling) and the program list every 3 s (one light Process list; paths only for new programs).
/// Everything stops when automation is off.
/// </summary>
public sealed partial class AutomationHost : IDisposable
{
    private const uint EventSystemForeground = 3, WinEventOutOfContext = 0;
    private readonly AutomationEngine engine;
    private readonly AutomationViewModel viewModel;
    private readonly IAudioEndpointReader reader;
    private readonly IAudioChangeSource changes;
    private readonly DispatcherQueueTimer programs, tick;
    private readonly WinEventProc foregroundCallback;
    private Dictionary<int, (string Name, string? Path)> lastPrograms = [];
    private RawSnapshot? lastOutputs;
    private (string Name, string? Path)? lastForeground;
    private nint hook;
    private bool running;

    private delegate void WinEventProc(nint hook, uint evt, nint hwnd, int idObject, int idChild, uint thread, uint time);

    [DllImport("user32.dll")]
    private static extern nint SetWinEventHook(uint min, uint max, nint module, WinEventProc callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint hwnd, out uint process);

    public AutomationHost(AutomationEngine engine, AutomationViewModel viewModel, IAudioEndpointReader reader, IAudioChangeSource changes, DispatcherQueue queue)
    {
        this.engine = engine; this.viewModel = viewModel; this.reader = reader; this.changes = changes;
        programs = queue.CreateTimer(); programs.Interval = TimeSpan.FromSeconds(3); programs.Tick += async (_, _) => await ScanProgramsAsync();
        tick = queue.CreateTimer(); tick.Interval = TimeSpan.FromMilliseconds(250); tick.Tick += async (_, _) => await TickAsync();
        foregroundCallback = OnForeground;
        changes.Changed += (_, _) => queue.TryEnqueue(async () => await ScanOutputsAsync());
        viewModel.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(AutomationViewModel.Running)) Update(); };
        Update();
    }

    /// <summary>Start or stop following the PC, as the switch and tray mode say.</summary>
    public void Update()
    {
        if (viewModel.Running == running) return;
        running = viewModel.Running;
        if (running)
        {
            _ = Task.Run(() => ReadPrograms([])).ContinueWith(t => lastPrograms = t.Result, TaskScheduler.FromCurrentSynchronizationContext());
            _ = ScanOutputsAsync();
            programs.Start();
            changes.Start();
            hook = SetWinEventHook(EventSystemForeground, EventSystemForeground, 0, foregroundCallback, 0, 0, WinEventOutOfContext);
            Log.Information("Automation: following the PC");
        }
        else
        {
            programs.Stop(); tick.Stop(); changes.Stop();
            if (hook != 0) { UnhookWinEvent(hook); hook = 0; }
            lastOutputs = null;
            Log.Information("Automation: stopped");
        }
    }

    private void Raise(AutomationEvent e)
    {
        engine.Handle(e);
        if (engine.HasPending) tick.Start();
    }

    private async Task TickAsync()
    {
        await engine.TickAsync(CancellationToken.None);
        if (!engine.HasPending) tick.Stop();
    }

    private async Task ScanProgramsAsync()
    {
        var known = lastPrograms;
        var now = await Task.Run(() => ReadPrograms(known)); // off the screen thread
        if (!running) return;
        foreach (var e in AutomationEvents.Programs(lastPrograms, now)) Raise(e);
        lastPrograms = now;
    }

    private async Task ScanOutputsAsync()
    {
        if (!running) return;
        try
        {
            var now = await reader.ReadAsync(CancellationToken.None);
            if (lastOutputs is not null) foreach (var e in AutomationEvents.Outputs(lastOutputs, now)) Raise(e);
            lastOutputs = now;
        }
        catch (Exception ex) { Log.Warning(ex, "Automation: outputs could not be read"); }
    }

    private void OnForeground(nint hookHandle, uint evt, nint hwnd, int idObject, int idChild, uint thread, uint time)
    {
        GetWindowThreadProcessId(hwnd, out var pid);
        var program = Describe((int)pid);
        if (program is null || program == lastForeground) return;
        if (lastForeground is { } previous) Raise(new AutomationEvent(TriggerKind.AppBackground, previous.Name, previous.Path));
        Raise(new AutomationEvent(TriggerKind.AppForeground, program.Value.Name, program.Value.Path));
        lastForeground = program;
    }

    private static Dictionary<int, (string Name, string? Path)> ReadPrograms(Dictionary<int, (string Name, string? Path)> known)
    {
        var result = new Dictionary<int, (string Name, string? Path)>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                if (known.TryGetValue(p.Id, out var k) && k.Name == p.ProcessName) result[p.Id] = k;
                else if (Describe(p) is { } d) result[p.Id] = d;
            }
        }
        return result;
    }

    private static (string Name, string? Path)? Describe(int pid)
    {
        try { using var p = Process.GetProcessById(pid); return Describe(p); }
        catch (ArgumentException) { return null; }
    }

    private static (string Name, string? Path)? Describe(Process p)
    {
        string? path = null;
        try { path = p.MainModule?.FileName; } catch (Exception) { /* protected process: the name is enough */ }
        try { return (p.ProcessName, path); } catch (InvalidOperationException) { return null; }
    }

    public void Dispose()
    {
        running = false;
        if (hook != 0) { UnhookWinEvent(hook); hook = 0; }
        programs.Stop(); tick.Stop(); changes.Stop();
    }
}

/// <summary>Screen tests: no real audio events.</summary>
public sealed class QuietChanges : IAudioChangeSource
{
    public event EventHandler? Changed { add { } remove { } }
    public void Start() { }
    public void Stop() { }
}
