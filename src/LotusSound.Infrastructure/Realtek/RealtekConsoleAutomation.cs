using System.Diagnostics;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.UIA3;
using LotusSound.Core.Realtek;
using Serilog;

namespace LotusSound.Infrastructure.Realtek;

/// <summary>
/// Drives the Realtek Audio Console (Store app of the Realtek UAD driver) through UI Automation, like a person would.
/// Lists are found by position on the jack page, options by their visible text, both learned from the user's own switch.
/// </summary>
public sealed class RealtekConsoleAutomation : IRealtekConsole
{
    private const string Family = "RealtekSemiconductorCorp.RealtekAudioControl_dt26b99r8h8gj";
    private const string WindowTitle = "Realtek Audio Console";
    private static readonly TimeSpan OpenTimeout = TimeSpan.FromSeconds(12);

    public bool IsInstalled => Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages", Family));

    public bool TryOpen()
    {
        if (!IsInstalled) return false;
        try { Process.Start(new ProcessStartInfo("explorer.exe", $@"shell:AppsFolder\{Family}!App") { UseShellExecute = true }); return true; }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }

    public Task<ConsoleRead> ReadOpenPageAsync(CancellationToken cancellation) => Task.Run(() =>
    {
      try
      {
        using var automation = new UIA3Automation();
        var window = FindWindow(automation);
        if (window is null) return new ConsoleRead(null, IsInstalled ? ConsoleProblem.NotOpen : ConsoleProblem.NotInstalled);
        var page = SelectedPage(window);
        var lists = Lists(window);
        if (page is null || lists.Count == 0) return new ConsoleRead(null, ConsoleProblem.PageNotFound);
        return new ConsoleRead(new ConsoleState(page, lists.Select(Selected).ToList()), ConsoleProblem.None);
      }
      catch (Exception ex) { Log.Warning(ex, "Reading the Realtek console failed"); return new ConsoleRead(null, ConsoleProblem.Unresponsive); }
    }, cancellation);

    public bool IsOpen
    {
        get
        {
            if (ConsoleCloak.Find(WindowTitle) != 0) return true;
            try { using var automation = new UIA3Automation(); return FindWindow(automation) is not null; } catch (Exception) { return false; }
        }
    }

    /// <summary>Closes by window message first: a hidden console is not always listed by UI Automation, and must not be left behind.</summary>
    public void Close()
    {
        var handle = ConsoleCloak.Find(WindowTitle);
        if (handle != 0 && ConsoleCloak.CloseWindow(handle, TimeSpan.FromSeconds(3))) { hidden = null; lastClosed = DateTime.UtcNow; return; }
        try { using var automation = new UIA3Automation(); FindWindow(automation)?.Patterns.Window.PatternOrDefault?.Close(); }
        catch (Exception ex) { Log.Warning(ex, "Closing the Realtek console failed"); }
        if (ConsoleCloak.Find(WindowTitle) != 0) Log.Warning("Realtek console still open after Close");
        hidden = null; // the window is gone; nothing to put back
    }

    private void CloseLeftover()
    {
        var handle = ConsoleCloak.Find(WindowTitle);
        if (hidden is null && ConsoleCloak.IsLeftover(handle)) { Log.Warning("Closing a Realtek console left hidden"); ConsoleCloak.CloseWindow(handle, TimeSpan.FromSeconds(3)); }
    }

    private static DateTime lastClosed = DateTime.MinValue;

    // The console opened by Lotus Sound for reading stays hidden until Close().
    private ConsoleCloak? hidden;

    /// <summary>Opens the console already hidden: polls for its window every 15 ms and makes it invisible before it can be seen.</summary>
    private async Task<(AutomationElement? Window, ConsoleCloak? Cloak)> LaunchHiddenAsync(UIA3Automation automation, CancellationToken cancellation)
    {
        // Opened again right after closing, the console comes back without its pages: give it a moment to finish closing.
        var wait = lastClosed + TimeSpan.FromSeconds(2.5) - DateTime.UtcNow;
        if (wait > TimeSpan.Zero) await Task.Delay(wait, cancellation);
        var focus = ConsoleCloak.Foreground();
        if (!TryOpen()) return (null, null);
        var until = DateTime.UtcNow + OpenTimeout;
        nint handle;
        while ((handle = ConsoleCloak.Find(WindowTitle)) == 0 && DateTime.UtcNow < until) await Task.Delay(15, cancellation);
        if (handle == 0) return (null, null);
        var cloak = ConsoleCloak.Hide(handle, focus);
        return (automation.FromHandle(handle), cloak);
    }

    /// <summary>Opens the console if needed (it stays open; the caller closes it) and reads the jack page with every option of every list.</summary>
    public Task<(ConsolePage? Page, ConsoleProblem Problem)> ReadJackPageAsync(CancellationToken cancellation) => Task.Run<(ConsolePage?, ConsoleProblem)>(async () =>
    {
        try
        {
            using var automation = new UIA3Automation();
            var window = await OpenAsync(automation, cancellation);
            if (window is null) return (null, IsInstalled ? ConsoleProblem.Unresponsive : ConsoleProblem.NotInstalled);
            // The jack page is the one whose lists offer a known input option; "item1" on the consoles seen so far.
            foreach (var pageId in new[] { "item1", "item2", "item3", "item0", "item4" })
            {
                if (!await GoToPageAsync(window, pageId, cancellation)) continue;
                var lists = new List<ConsoleList>();
                var all = Lists(window);
                for (var i = 0; i < all.Count; i++)
                {
                    var list = all[i];
                    var options = new List<string>();
                    if (list.IsEnabled)
                    {
                        list.Expand();
                        await Task.Delay(300, cancellation);
                        options.AddRange(list.FindAllDescendants(cf => cf.ByControlType(ControlType.ListItem)).Select(o => o.Properties.Name.ValueOrDefault ?? "").Where(n => n.Length > 0));
                        try { list.Collapse(); } catch (Exception) { /* closed already */ }
                    }
                    lists.Add(new ConsoleList(i, Selected(list), list.IsEnabled, options));
                }
                hidden?.RestoreFocus();
                if (lists.Any(l => ConsoleOptions.Find(l.Options, ConsoleOptions.Input) is not null)) return (new ConsolePage(pageId, lists), ConsoleProblem.None);
            }
            return (null, ConsoleProblem.PageNotFound);
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { Log.Warning(ex, "Reading the Realtek jack page failed"); return (null, ConsoleProblem.Unresponsive); }
    }, cancellation);

    private async Task<AutomationElement?> OpenAsync(UIA3Automation automation, CancellationToken cancellation)
    {
        CloseLeftover();
        var window = FindWindow(automation);
        if (window is not null) { await RestoreAsync(window, cancellation); return window; }
        (window, hidden) = await LaunchHiddenAsync(automation, cancellation);
        return window;
    }

    public Task<ConsoleProblem> ApplyAsync(string pageId, IReadOnlyList<ConsoleChoice> choices, CancellationToken cancellation) => Task.Run(async () =>
    {
        CloseLeftover();
        using var automation = new UIA3Automation();
        var window = FindWindow(automation);
        var opened = false;
        var restored = false;
        ConsoleCloak? cloak = null;
        if (window is null)
        {
            if (!IsInstalled) return ConsoleProblem.NotInstalled;
            opened = true;
            (window, cloak) = await LaunchHiddenAsync(automation, cancellation);
            if (window is null) return ConsoleProblem.Unresponsive;
        }
        else
        {
            // Minimized by the user: it must come back to normal to show its pages, so it is hidden first.
            if (window.Patterns.Window.PatternOrDefault?.WindowVisualState.ValueOrDefault == WindowVisualState.Minimized)
                cloak = ConsoleCloak.Hide(window.Properties.NativeWindowHandle.ValueOrDefault, ConsoleCloak.Foreground());
            restored = await RestoreAsync(window, cancellation);
        }
        try
        {
            if (!await GoToPageAsync(window, pageId, cancellation)) return ConsoleProblem.PageNotFound;
            foreach (var choice in choices)
            {
                // The page redraws itself when a jack changes (its lists vanish for a moment): try again a few times.
                var result = ConsoleProblem.Unresponsive;
                for (var attempt = 0; attempt < 3; attempt++)
                {
                    try { result = await ChooseAsync(window, choice, cancellation); }
                    catch (Exception ex) when (ex is not OperationCanceledException) { Log.Debug(ex, "Realtek console redrew; trying again"); result = ConsoleProblem.Unresponsive; }
                    if (result != ConsoleProblem.Unresponsive) break;
                    await Task.Delay(700, cancellation);
                }
                if (result != ConsoleProblem.None) return result;
            }
            return ConsoleProblem.None;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Log.Warning(ex, "Realtek console automation failed");
            return ConsoleProblem.Unresponsive;
        }
        finally
        {
            cloak?.RestoreFocus();
            if (opened) Close();
            else if (restored) try { window.Patterns.Window.PatternOrDefault?.SetWindowVisualState(WindowVisualState.Minimized); } catch (Exception) { /* as the user had it */ }
            if (!opened) cloak?.Dispose(); // a closed window needs nothing back; a minimized one gets its own style again
        }
    }, cancellation);

    private static async Task<ConsoleProblem> ChooseAsync(AutomationElement window, ConsoleChoice choice, CancellationToken cancellation)
    {
        var lists = Lists(window);
        if (choice.Index >= lists.Count) return ConsoleProblem.Unresponsive; // redrawing
        var list = lists[choice.Index];
        if (Selected(list) == choice.Option) return ConsoleProblem.None;
        if (!list.IsEnabled) return ConsoleProblem.OptionNotFound;
        list.Expand();
        await Task.Delay(300, cancellation);
        var item = list.FindFirstDescendant(cf => cf.ByName(choice.Option));
        if (item is null) { try { list.Collapse(); } catch (Exception) { /* closed */ } return ConsoleProblem.OptionNotFound; }
        item.Patterns.SelectionItem.Pattern.Select();
        try { list.Collapse(); } catch (Exception) { /* already closed by the selection */ }
        // The console applies through its service; give it time and read the list again.
        var until = DateTime.UtcNow + TimeSpan.FromSeconds(4);
        while (SelectedAt(window, choice.Index) != choice.Option && DateTime.UtcNow < until) await Task.Delay(200, cancellation);
        return SelectedAt(window, choice.Index) == choice.Option ? ConsoleProblem.None : ConsoleProblem.Unresponsive;
    }

    private static string? SelectedAt(AutomationElement window, int index)
    {
        try { var lists = Lists(window); return index < lists.Count ? Selected(lists[index]) : null; }
        catch (Exception) { return null; }
    }

    /// <summary>A minimized console is suspended by Windows and shows no pages to UI Automation: bring it back to normal first.</summary>
    private static async Task<bool> RestoreAsync(AutomationElement window, CancellationToken cancellation)
    {
        try
        {
            var pattern = window.Patterns.Window.PatternOrDefault;
            if (pattern is null || pattern.WindowVisualState.ValueOrDefault != WindowVisualState.Minimized) return false;
            pattern.SetWindowVisualState(WindowVisualState.Normal);
            await Task.Delay(1500, cancellation);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { Log.Warning(ex, "Restoring the Realtek console failed"); return false; }
    }

    private static AutomationElement? FindWindow(UIA3Automation automation)
    {
        var found = automation.GetDesktop().FindFirstChild(cf => cf.ByName(WindowTitle).And(cf.ByControlType(ControlType.Window)));
        if (found is not null) return found;
        var handle = ConsoleCloak.Find(WindowTitle); // hidden by us: not always among the desktop's children
        return handle != 0 ? automation.FromHandle(handle) : null;
    }

    /// <summary>The navigation item that is selected now (its AutomationId, e.g. "item1" for the device settings page).</summary>
    private static string? SelectedPage(AutomationElement window) =>
        window.FindAllDescendants(cf => cf.ByControlType(ControlType.ListItem).And(cf.ByClassName("ListViewItem")))
            .Where(i => i.Patterns.SelectionItem.PatternOrDefault?.IsSelected.ValueOrDefault == true)
            .Select(i => i.Properties.AutomationId.ValueOrDefault).FirstOrDefault(id => !string.IsNullOrEmpty(id));

    private static async Task<bool> GoToPageAsync(AutomationElement window, string pageId, CancellationToken cancellation)
    {
        if (SelectedPage(window) == pageId && Lists(window).Count > 0) return true;
        // A console that was just opened shows its menu only after a moment.
        var until = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        AutomationElement? nav = null;
        while ((nav = window.FindFirstDescendant(cf => cf.ByAutomationId(pageId).And(cf.ByClassName("ListViewItem")))) is null && DateTime.UtcNow < until)
            await Task.Delay(300, cancellation);
        if (nav?.Patterns.SelectionItem.PatternOrDefault is not { } select) return false;
        select.Select();
        until = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (Lists(window).Count == 0 && DateTime.UtcNow < until) await Task.Delay(200, cancellation);
        return Lists(window).Count > 0;
    }

    private static List<ComboBox> Lists(AutomationElement window) =>
        window.FindAllDescendants(cf => cf.ByControlType(ControlType.ComboBox)).Select(e => e.AsComboBox()).ToList();

    private static string? Selected(ComboBox list)
    {
        if (!list.IsEnabled) return null;
        var selection = list.Patterns.Selection.PatternOrDefault?.Selection.ValueOrDefault;
        return selection is { Length: > 0 } ? selection[0].Properties.Name.ValueOrDefault : null;
    }
}
