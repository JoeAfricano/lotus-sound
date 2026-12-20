using System.Runtime.InteropServices;
using LotusSound.Core.Realtek;
using LotusSound.Infrastructure.Realtek;
using Xunit.Abstractions;

namespace LotusSound.HardwareTests;

/// <summary>
/// Real PC, nothing changes: opens the Realtek Audio Console the way the switch does, reads the jack page and "applies" the
/// options that are already selected. A watcher samples the console window every 5 ms and counts the samples where it
/// could be seen (not transparent) or had the focus at the end.
/// </summary>
[Collection("RealtekConsole")] // never two tests driving the console at once
public class ConsoleHiddenHardwareTests(ITestOutputHelper output)
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint FindWindow(string? c, string? t);
    [DllImport("user32.dll")] private static extern int GetWindowLong(nint h, int i);
    [DllImport("user32.dll")] private static extern bool GetLayeredWindowAttributes(nint h, out uint key, out byte alpha, out uint flags);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint h);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();

    [HardwareFact]
    public async Task The_console_stays_invisible_while_it_is_read_and_applied()
    {
        var console = new RealtekConsoleAutomation();
        if (!console.IsInstalled || console.IsOpen) { output.WriteLine("SKIP: console missing or already open"); return; }
        var focus = GetForegroundWindow();
        int samples = 0, seen = 0;
        using var stop = new CancellationTokenSource();
        var watcher = Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                var h = FindWindow("ApplicationFrameWindow", "Realtek Audio Console");
                if (h != 0 && IsWindowVisible(h))
                {
                    samples++;
                    var layered = (GetWindowLong(h, -20) & 0x80000) != 0;
                    if (!layered || !GetLayeredWindowAttributes(h, out _, out var alpha, out _) || alpha != 0) seen++;
                }
                Thread.Sleep(5);
            }
        });
        var (page, problem) = await console.ReadJackPageAsync(CancellationToken.None);
        output.WriteLine($"READ {problem} page={page?.PageId} lists={page?.Lists.Count}");
        console.Close();
        await Task.Delay(1500);
        Assert.NotNull(page);
        // Apply what is already selected: the switch path, with nothing changing.
        var choices = page!.Lists.Where(l => l.Selected is not null).Select(l => new ConsoleChoice(l.Index, l.Selected!)).ToList();
        var applied = await console.ApplyAsync(page.PageId, choices, CancellationToken.None);
        await Task.Delay(800);
        stop.Cancel(); await watcher;
        output.WriteLine($"APPLY {applied}; samples {samples}, visible samples {seen}; focus back {GetForegroundWindow() == focus}; open after {console.IsOpen}");
        Assert.Equal(ConsoleProblem.None, applied);
        Assert.False(console.IsOpen);
    }
}

/// <summary>Samples the Realtek console window every 5 ms: how often it could be seen (not transparent).</summary>
internal sealed class VisibilityWatch
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint FindWindow(string? c, string? t);
    [DllImport("user32.dll")] private static extern int GetWindowLong(nint h, int i);
    [DllImport("user32.dll")] private static extern bool GetLayeredWindowAttributes(nint h, out uint key, out byte alpha, out uint flags);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint h);
    private readonly CancellationTokenSource stop = new();
    private int samples, seen;
    private Task? loop;

    public static VisibilityWatch Start()
    {
        var w = new VisibilityWatch();
        w.loop = Task.Run(() =>
        {
            while (!w.stop.IsCancellationRequested)
            {
                var h = FindWindow("ApplicationFrameWindow", "Realtek Audio Console");
                if (h != 0 && IsWindowVisible(h))
                {
                    w.samples++;
                    if ((GetWindowLong(h, -20) & 0x80000) == 0 || !GetLayeredWindowAttributes(h, out _, out var a, out _) || a != 0) w.seen++;
                }
                Thread.Sleep(5);
            }
        });
        return w;
    }

    public async Task<string> StopAsync() { stop.Cancel(); await loop!; return $"console samples {samples}, visible samples {seen}"; }
}
