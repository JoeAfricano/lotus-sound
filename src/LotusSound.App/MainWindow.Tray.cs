using System.Globalization;
using LotusSound.Core.QuickSwitch;
using LotusSound.Core.Realtek;
using Microsoft.UI.Windowing;
using Serilog;

namespace LotusSound.App;

// Modo bandeja (M5, ADR-006): icon + Ctrl+Alt+F12 only while the user has it on. Hidden window = no page on screen,
// so pages release their audio listeners; what stays is the icon's message window, which only wakes on Windows messages.
public sealed partial class MainWindow
{
    private const int MenuOpen = 1, MenuExit = 2, MenuTargetBase = 100;
    private TrayIcon? tray;
    private bool exiting, toldAboutTray, hidden, switching;

    private string T(string key) => ViewModel.Text[key];
    private string F(string key, params object[] args) => string.Format(CultureInfo.GetCultureInfo(ViewModel.Text.Language), T(key), args);

    private void SetUpTray()
    {
        settings.TrayModeChanged += (_, _) => ApplyTrayMode();
        settings.HotkeyChanged += (_, _) =>
        {
            if (tray is null) return;
            var ok = tray.ChangeHotkey(settings.Hotkey);
            settings.ReportHotkey(ok);
            Log.Information("Hotkey changed to {Hotkey} (registered: {Ok})", settings.Hotkey.Label, ok);
        };
        // Travar saída padrão: listens only if the user turned it on; checks arrive from a worker thread.
        outputLock.Checked += (_, outcome) => DispatcherQueue.TryEnqueue(() =>
        {
            settings.UpdateLockText();
            if (outcome == LotusSound.Core.QuickSwitch.LockOutcome.GaveUp) tray?.Notify(T("Settings_Lock_Title"), F("Settings_Lock_GaveUp", outputLock.LockedName ?? ""));
            if (outcome == LotusSound.Core.QuickSwitch.LockOutcome.Restored) Log.Information("Output lock: Windows moved the default, went back to {Name}", outputLock.LockedName);
        });
        outputLock.Start();
        AppWindow.Closing += (_, args) =>
        {
            if (exiting || tray is null) return;
            args.Cancel = true;
            HideToTray();
        };
        Closed += (_, _) => { tray?.Dispose(); tray = null; };
        ApplyTrayMode();
    }

    private void ApplyTrayMode()
    {
        if (settings.TrayEnabled && tray is null)
        {
            tray = new TrayIcon(T("App_Name"), settings.Hotkey);
            tray.Open += (_, _) => ShowFromTray();
            tray.Hotkey += (_, _) => _ = SwitchAsync(null);
            tray.MenuRequested += (_, _) => _ = ShowTrayMenuAsync();
            settings.ReportHotkey(tray.HotkeyRegistered);
            Log.Information("Tray mode on (hotkey registered: {Hotkey})", tray.HotkeyRegistered);
            _ = RefreshTooltipAsync();
        }
        else if (!settings.TrayEnabled && tray is not null)
        {
            tray.Dispose();
            tray = null;
            settings.ReportHotkey(null);
            Log.Information("Tray mode off");
            if (hidden) ShowFromTray();
        }
    }

    /// <summary>Start with Windows: open hidden in the tray. Only when tray mode is on; otherwise the window shows as usual.</summary>
    public bool StartInTray()
    {
        if (tray is null) return false;
        hidden = true;
        SectionHost.Content = null;
        return true;
    }

    private void HideToTray()
    {
        hidden = true;
        AppWindow.Hide();
        SectionHost.Content = null; // pages unload: nothing on screen, nothing listening for them
        if (!toldAboutTray) { toldAboutTray = true; tray?.Notify(T("Tray_HiddenTitle"), F("Tray_HiddenBody", settings.Hotkey.Label)); }
    }

    /// <summary>From the tray icon, or from a second launch of the app.</summary>
    public void ShowFromTray()
    {
        if (hidden && ViewModel.Selected.Key is { } key && views.TryGetValue(key, out var view))
        {
            SectionHost.ContentTransitions = [];
            SectionHost.Content = view;
        }
        hidden = false;
        AppWindow.Show();
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter) presenter.Restore();
        Activate();
        Foreground.Bring(WinRT.Interop.WindowNative.GetWindowHandle(this));
    }

    private async Task ShowTrayMenuAsync()
    {
        if (tray is null) return;
        IReadOnlyList<SwitchTarget> targets;
        try { targets = await quick.TargetsAsync(CancellationToken.None); }
        catch (Exception ex) { Log.Warning(ex, "Tray: reading outputs failed"); targets = []; }
        var items = new List<TrayMenuItem>
        {
            new(0, targets.FirstOrDefault(t => t.IsCurrent) is { } now ? F("Tray_Status", Label(now)) : T("Tray_StatusUnknown"), Enabled: false),
            new(0, "", Separator: true),
        };
        if (targets.Count == 0) items.Add(new(0, T("Tray_NoTargets"), Enabled: false));
        items.AddRange(targets.Select((t, i) => new TrayMenuItem(MenuTargetBase + i, Label(t), Checked: t.IsCurrent)));
        items.Add(new(0, "", Separator: true));
        items.Add(new(MenuOpen, T("Tray_Open")));
        items.Add(new(MenuExit, T("Tray_Exit")));
        if (tray is null) return;
        var chosen = tray.ShowMenu(items);
        if (chosen == MenuOpen) ShowFromTray();
        else if (chosen == MenuExit) { exiting = true; Close(); }
        else if (chosen >= MenuTargetBase && chosen - MenuTargetBase < targets.Count) await SwitchAsync(targets[chosen - MenuTargetBase]);
    }

    private string Label(SwitchTarget t) => t.Realtek switch
    {
        OutputTarget.Speakers => F("Tray_RealtekTarget", T("Role_Speakers"), t.Name),
        OutputTarget.Headphones => F("Tray_RealtekTarget", T("Role_Headphones"), t.Name),
        _ => t.Name,
    };

    /// <summary>A chosen target, or the next one (hotkey). Failures show a balloon; a success is confirmed by the sound only.</summary>
    private async Task<string?> SwitchAsync(SwitchTarget? target)
    {
        if (switching) return null;
        switching = true;
        string? problem = null;
        try
        {
            var r = target is null ? await quick.ToggleAsync(CancellationToken.None) : await quick.SwitchAsync(target, CancellationToken.None);
            Log.Information("Quick switch {Target} -> {Status} ({State} {Reason})", r.Target?.Key, r.Status, r.Check.State, r.Check.Reason);
            if (r.Status is not (QuickSwitchStatus.Done or QuickSwitchStatus.AlreadyThere)) { problem = Problem(r); tray?.Notify(T("Tray_SwitchFailedTitle"), problem); }
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Quick switch failed");
            problem = T("Retask_Problem_Unexpected");
            tray?.Notify(T("Tray_SwitchFailedTitle"), problem);
        }
        finally { switching = false; }
        await retask.RefreshAsync();
        await RefreshTooltipAsync();
        return problem;
    }

    private string Problem(QuickSwitchResult r) => r.Status switch
    {
        QuickSwitchStatus.NoTargets => T("QuickSwitch_NoTargets"),
        QuickSwitchStatus.Unavailable => T("QuickSwitch_Unavailable"),
        QuickSwitchStatus.RevertedAfterFailure => F("QuickSwitch_Reverted", r.Target is { } t ? Label(t) : ""),
        QuickSwitchStatus.RealtekProblem when r.Realtek is { Status: SwitchStatus.ConsoleProblem } rt => T($"Retask_Problem_Console_{rt.Console}"),
        QuickSwitchStatus.RealtekProblem when r.Realtek is { } rt => F($"Retask_Result_{rt.Status}", rt.Now switch
        {
            OutputTarget.Speakers => T("Role_Speakers"), OutputTarget.Headphones => T("Role_Headphones"), _ => T("Retask_Now_Unknown"),
        }),
        _ => F("QuickSwitch_Failed", r.Target is { } t ? Label(t) : ""),
    };

    private async Task RefreshTooltipAsync()
    {
        if (tray is null) return;
        try
        {
            var now = (await quick.TargetsAsync(CancellationToken.None)).FirstOrDefault(t => t.IsCurrent);
            tray?.SetTooltip(T("App_Name") + "\n" + (now is null ? T("Tray_StatusUnknown") : F("Tray_Status", Label(now))));
        }
        catch (Exception ex) { Log.Warning(ex, "Tray tooltip"); }
    }
}
