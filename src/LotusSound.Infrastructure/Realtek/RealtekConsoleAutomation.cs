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

    public Task<ConsoleProblem> ApplyAsync(string pageId, IReadOnlyList<ConsoleChoice> choices, CancellationToken cancellation) => Task.Run(async () =>
    {
        using var automation = new UIA3Automation();
        var window = FindWindow(automation);
        var opened = false;
        if (window is null)
        {
            if (!TryOpen()) return ConsoleProblem.NotInstalled;
            opened = true;
            var until = DateTime.UtcNow + OpenTimeout;
            while (window is null && DateTime.UtcNow < until) { await Task.Delay(300, cancellation); window = FindWindow(automation); }
            if (window is null) return ConsoleProblem.Unresponsive;
        }
        try
        {
            if (!await GoToPageAsync(window, pageId, cancellation)) return ConsoleProblem.PageNotFound;
            foreach (var choice in choices)
            {
                var lists = Lists(window);
                if (choice.Index >= lists.Count) return ConsoleProblem.PageNotFound;
                var list = lists[choice.Index];
                if (Selected(list) == choice.Option) continue;
                if (!list.IsEnabled) return ConsoleProblem.OptionNotFound;
                list.Expand();
                await Task.Delay(300, cancellation);
                var item = list.FindFirstDescendant(cf => cf.ByName(choice.Option));
                if (item is null) { list.Collapse(); return ConsoleProblem.OptionNotFound; }
                item.Patterns.SelectionItem.Pattern.Select();
                try { list.Collapse(); } catch (Exception) { /* already closed by the selection */ }
                // The console applies through its service; give it time and read the list again.
                var until = DateTime.UtcNow + TimeSpan.FromSeconds(4);
                while (Selected(Lists(window)[choice.Index]) != choice.Option && DateTime.UtcNow < until) await Task.Delay(200, cancellation);
                if (Selected(Lists(window)[choice.Index]) != choice.Option) return ConsoleProblem.Unresponsive;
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
            if (opened) try { window.Patterns.Window.PatternOrDefault?.Close(); } catch (Exception) { /* closing is a courtesy */ }
        }
    }, cancellation);

    private static AutomationElement? FindWindow(UIA3Automation automation) =>
        automation.GetDesktop().FindFirstChild(cf => cf.ByName(WindowTitle).And(cf.ByControlType(ControlType.Window)));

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
