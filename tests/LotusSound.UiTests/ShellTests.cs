using System.Diagnostics;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Capturing;
using FlaUI.UIA3;

namespace LotusSound.UiTests;

public sealed class UiFactAttribute : FactAttribute
{
    public UiFactAttribute() { if (Environment.GetEnvironmentVariable("LOTUSSOUND_UI_TESTS") != "1") Skip = "Screen tests run only through tools\\Run-UiTests.ps1."; }
}

/// <summary>
/// Drives a development instance with throwaway data and fake audio (the reference PC snapshot).
/// Never presses an action button and never touches the real audio devices.
/// </summary>
[Collection("OneAppAtATime")] // a single dev instance can run at a time (mutex): never run screen tests in parallel
public class ShellTests
{
    private static readonly (string Id, string Title)[] Sections =
    [
        ("Nav_home", "Som no seu controle"), ("Nav_connections", "Conexões"), ("Nav_sound", "Som"), ("Nav_help", "Ajuda"), ("Nav_settings", "Configurações"),
    ];

    private static string Root()
    {
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "LotusSound.slnx"))) root = Path.GetDirectoryName(root)!;
        return root;
    }

    private static string AppPath() =>
        Environment.GetEnvironmentVariable("LOTUSSOUND_UI_APP") is { Length: > 0 } given ? given
        : Directory.GetFiles(Path.Combine(Root(), "src", "LotusSound.App", "bin"), "LotusSound.App.exe", SearchOption.AllDirectories)
            .Where(p => p.Contains("Debug")).OrderByDescending(File.GetLastWriteTimeUtc).First();

    internal static string Shots()
    {
        var shots = Environment.GetEnvironmentVariable("LOTUSSOUND_UI_SHOTS") ?? Path.Combine(Path.GetTempPath(), "lotussound-ui");
        Directory.CreateDirectory(shots);
        return shots;
    }

    /// <summary>Prints the window only after it is in front: a screen capture would otherwise pick up whatever covers it.</summary>
    internal static void Shot(Window window, string path)
    {
        try { window.SetForeground(); } catch (Exception) { }
        Thread.Sleep(300);
        Capture.Element(window).ToFile(path);
    }

    private static void RunApp(Action<Window> test) => RunApp((window, _, _) => test(window));

    internal static void RunApp(Action<Window, Application, ProcessStartInfo> test)
    {
        var exe = AppPath();
        var start = new ProcessStartInfo(exe, "--dev-instance --lang=pt-BR") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! };
        start.Environment["LOTUSSOUND_DATA_DIR"] = Path.Combine(Path.GetTempPath(), "lotussound-ui-data", Guid.NewGuid().ToString("N"));
        start.Environment["LOTUSSOUND_FAKE_AUDIO"] = Path.Combine(Root(), "tests", "LotusSound.UiTests", "Fixtures", "reference-pc-two-outputs.json"); // reference PC + one more active output (Steam), so "Tocar em" shows
        using var app = Application.Launch(start);
        using var automation = new UIA3Automation();
        try
        {
            var window = FlaUI.Core.Tools.Retry.WhileNull(() => app.GetMainWindow(automation, TimeSpan.FromSeconds(2)),
                TimeSpan.FromSeconds(60), TimeSpan.FromMilliseconds(500), ignoreException: true).Result;
            Assert.NotNull(window);
            test(window, app, start);
        }
        finally
        {
            // Wait for the process to be gone: with tray mode on, closing only hides it, and the next test must start a fresh app.
            var id = app.ProcessId;
            try { app.Close(); } catch (Exception) { }
            try { using var p = Process.GetProcessById(id); if (!p.WaitForExit(1500)) { p.Kill(); p.WaitForExit(10000); } }
            catch (ArgumentException) { /* already gone */ }
        }
    }

    [UiFact]
    public void Home_shows_the_current_output_and_the_rear_jacks_of_the_reference_PC() => RunApp(window =>
    {
        var current = Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("CurrentOutput")) is { } e && e.Name.Contains("Realtek") ? e : null, "CurrentOutput");
        Assert.Equal("Alto-falantes (Realtek(R) Audio)", current.Name);
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("SetupOpenConnections")), "setup card"); // nothing declared yet: one card, one button
        Assert.Equal("0 de 3", window.FindFirstDescendant(cf => cf.ByAutomationId("MissionCount"))?.Name);
        Thread.Sleep(450);
        Shot(window, Path.Combine(Shots(), "00-home-summary.png"));
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("Nav_connections")), "nav").Patterns.SelectionItem.Pattern.Select();
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("Jack_Rear_Verde_0")), "green jack");
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("Jack_Rear_Azul_1")), "blue jack");
        Thread.Sleep(450);
        Shot(window, Path.Combine(Shots(), "00-home-panel.png"));
        // A player with a USB or Bluetooth headset can skip the mission: Início shows the summary instead.
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("Nav_home")), "nav home").Patterns.SelectionItem.Pattern.Select();
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("MissionSkip")), "skip").AsButton().Invoke();
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("SetupOpenConnections")) is null ? window : null, "mission gone after skip");
        // "Tocar em": every active output, the current one first lit.
        Retry(() => window.FindFirstDescendant(cf => cf.ByName("Alto-falantes (Steam Streaming Speakers)")), "play on steam");
        Thread.Sleep(450);
        Shot(window, Path.Combine(Shots(), "00-home-play-on.png"));
        // Meus sons: create one (name only; saving changes nothing in Windows) and it shows as a card.
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("ProfileNew")), "new profile").AsButton().Invoke();
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("ProfileName")), "name").AsTextBox().Text = "Ranqueada";
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("ProfileArt_crosshair")), "art").AsButton().Invoke();
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton")), "save").AsButton().Invoke();
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("Profile_Ranqueada")), "profile card");
        foreach (var (name, art) in new[] { ("Filme", "film"), ("Noite", "moon"), ("Corrida", "car") })
        {
            Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("ProfileNew")), "new profile").AsButton().Invoke();
            Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("ProfileName")), "name").AsTextBox().Text = name;
            Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("ProfileArt_" + art)), "art").AsButton().Invoke();
            if (art == "car") { Thread.Sleep(300); Shot(window, Path.Combine(Shots(), "00-home-profile-editor.png")); }
            Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton")), "save").AsButton().Invoke();
            Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("Profile_" + name)), "profile card");
        }
        Thread.Sleep(450);
        Shot(window, Path.Combine(Shots(), "00-home-profiles.png"));
    });

    [UiFact]
    public void Connections_explains_case_B_after_choosing_speakers_and_headphones() => RunApp(window =>
    {
        var nav = Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("Nav_connections")), "nav");
        nav.Patterns.SelectionItem.Pattern.Select();
        Choose(window, "Slot_Rear_0000FF_0", "Caixa");
        Choose(window, "Slot_Rear_00FF00_0", "Fone");
        var title = Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("CaseTitle")) is { Name: "Mesmo dispositivo de som" } e ? e : null, "case B");
        Assert.Equal("Mesmo dispositivo de som", title.Name);
        title.Patterns.ScrollItem.PatternOrDefault?.ScrollIntoView();
        Thread.Sleep(450);
        Shot(window, Path.Combine(Shots(), "02b-connections-case-b.png"));
        // Back on Início, the summary says where each thing is.
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("Nav_home")), "nav").Patterns.SelectionItem.Pattern.Select();
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("MissionCount")) is { Name: "2 de 3" } e ? e : null, "mission 2 of 3"); // caixa and fone marked, switch not prepared (screen tests never touch the console)
        Assert.Contains("✓", window.FindFirstDescendant(cf => cf.ByAutomationId("MissionStep1"))?.Name);
        Thread.Sleep(450);
        Shot(window, Path.Combine(Shots(), "02c-home-summary.png"));
    });

    [UiFact]
    public void Mixer_groups_the_programs_and_ChatMix_moves() => RunApp(window =>
    {
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("Nav_sound")), "nav").Patterns.SelectionItem.Pattern.Select();
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("App_cs2")), "game slider");
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("App_Discord")), "chat slider");
        var mix = Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("ChatMix")), "chatmix");
        mix.Patterns.RangeValue.Pattern.SetValue(-50);
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("ChatMixText")) is { Name: "50% para o jogo" } e ? e : null, "chatmix text");
        Thread.Sleep(450);
        Shot(window, Path.Combine(Shots(), "06-mixer.png"));
    });

    [UiFact]
    public void Equalizer_applies_a_preset_after_confirmation_and_never_claims_processing() => RunApp(window =>
    {
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("Nav_sound")), "nav").Patterns.SelectionItem.Pattern.Select();
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("Part_eq")), "eq part").Patterns.SelectionItem.Pattern.Select();
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("EqPresetGallery")), "presets").FindAllChildren()[1].Patterns.SelectionItem.Pattern.Select(); // 2nd card: Passos (FPS competitivo)
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("EqPresetDescription")) is { } d && d.Name.StartsWith("Menos explosão") ? d : null, "footsteps chosen");
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("EqScene_Footsteps")), "scene").AsButton().Invoke(); // silent player in screen tests
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("EqApply")), "apply").Patterns.Invoke.Pattern.Invoke();
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton")), "confirm").Patterns.Invoke.Pattern.Invoke();
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("EqStatus")) is { } s && s.Name.StartsWith("Gravado e conferido") ? s : null, "applied");
        Retry(() => window.FindFirstDescendant(cf => cf.ByName("NÃO VERIFICADO")), "processing not verified");
        Thread.Sleep(450);
        Shot(window, Path.Combine(Shots(), "07-equalizer.png"));
    });

    [UiFact]
    public void A_sound_gets_its_own_cover_image_through_the_Windows_file_picker() => RunApp((window, _, start) =>
    {
        var picture = Path.Combine(Root(), "src", "LotusSound.App", "Assets", "LotusSoundMark.png");
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("ProfileNew")), "new profile").AsButton().Invoke();
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("ProfileName")), "name").AsTextBox().Text = "Capa minha";
        // Invoke returns only when the picker closes, so press it from another thread.
        var press = Task.Run(() => Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("ProfileImage")), "image").AsButton().Invoke());
        var desktop = window.Automation.GetDesktop();
        var fileName = Retry(() => desktop.FindFirstDescendant(cf => cf.ByAutomationId("1148").And(cf.ByControlType(FlaUI.Core.Definitions.ControlType.Edit))), "file name box");
        fileName.AsTextBox().Text = picture;
        var dialog = fileName.Parent; while (dialog is not null && dialog.ControlType != FlaUI.Core.Definitions.ControlType.Window) dialog = dialog.Parent;
        Retry(() => dialog!.FindFirstChild(cf => cf.ByAutomationId("1")), "open").AsButton().Invoke();
        press.Wait(TimeSpan.FromSeconds(10));
        Thread.Sleep(600);
        Shot(window, Path.Combine(Shots(), "11-profile-own-cover-editor.png"));
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton")), "save").AsButton().Invoke();
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("Profile_Capa minha")), "profile card");
        var covers = Directory.GetFiles(Path.Combine(start.Environment["LOTUSSOUND_DATA_DIR"]!, "covers"));
        Assert.Single(covers); // a copy in the app's own folder; the original picture is untouched
        Assert.Equal(new FileInfo(picture).Length, new FileInfo(covers[0]).Length);
        Thread.Sleep(450);
        Shot(window, Path.Combine(Shots(), "11-profile-own-cover.png"));
    });

    [UiFact]
    public void Automation_starts_off_and_a_profile_runs_and_is_recorded() => RunApp(window =>
    {
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("Nav_settings")), "nav").Patterns.SelectionItem.Pattern.Select();
        Part(window, "Part_automation");
        var toggle = Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("AutoToggle")), "auto toggle");
        Assert.Equal(FlaUI.Core.Definitions.ToggleState.Off, toggle.Patterns.Toggle.Pattern.ToggleState.Value);
        Assert.Equal(FlaUI.Core.Definitions.ToggleState.Off, Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("Rule_ex-game-open")), "example").Patterns.Toggle.Pattern.ToggleState.Value);
        toggle.Patterns.Toggle.Pattern.Toggle();
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("AutoState")) is { } s && s.Name.StartsWith("Ligada:") ? s : null, "running");
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("play")), "profile").Patterns.Invoke.Pattern.Invoke();
        var run = Retry(() => window.FindFirstDescendant(cf => cf.ByName("Jogar · EqPreset:footsteps")), "run recorded");
        if (run.Patterns.ScrollItem.IsSupported) run.Patterns.ScrollItem.Pattern.ScrollIntoView();
        Thread.Sleep(450);
        Shot(window, Path.Combine(Shots(), "10-automation.png"));
    });

    [UiFact]
    public void Restore_everything_asks_first_turns_automation_off_and_lists_it_in_the_history() => RunApp(window =>
    {
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("Nav_settings")), "nav").Patterns.SelectionItem.Pattern.Select();
        Part(window, "Part_automation");
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("AutoToggle")), "auto toggle").Patterns.Toggle.Pattern.Toggle();
        Part(window, "Part_updates");
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("UpdateText")) is { } u && u.Name.StartsWith("O projeto ainda não tem") ? u : null, "no repository");
        Part(window, "Part_safety");
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("RestoreAll")), "restore").Patterns.Invoke.Pattern.Invoke();
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("PrimaryButton")), "confirm").Patterns.Invoke.Pattern.Invoke();
        var done = Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("RestoreText")) is { } t && t.Name == "Tudo restaurado e conferido." ? t : null, "restored");
        Part(window, "Part_automation");
        Assert.Equal(FlaUI.Core.Definitions.ToggleState.Off, Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("AutoToggle")), "auto toggle").Patterns.Toggle.Pattern.ToggleState.Value);
        Part(window, "Part_safety");
        Retry(() => window.FindFirstDescendant(cf => cf.ByName("Restaurar tudo · tudo restaurado")), "history");
        if (done.Patterns.ScrollItem.IsSupported) done.Patterns.ScrollItem.Pattern.ScrollIntoView();
        Thread.Sleep(450);
        Shot(window, Path.Combine(Shots(), "11-settings-restore.png"));
    });

    [UiFact]
    public void Language_chosen_in_settings_is_used_when_the_app_opens_again() => RunApp((window, app, start) =>
    {
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("Nav_settings")), "nav").Patterns.SelectionItem.Pattern.Select();
        var language = Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("Language")), "language").AsComboBox();
        language.Patterns.ScrollItem.PatternOrDefault?.ScrollIntoView();
        language.Select("English");
        Retry(() => window.FindFirstDescendant(cf => cf.ByName("Salvo. Feche e abra o Lotus Sound para ver no novo idioma.")), "saved note");
        using (var p = Process.GetProcessById(app.ProcessId)) { p.Kill(); p.WaitForExit(10000); }
        var again = new ProcessStartInfo(start.FileName, "--dev-instance") { UseShellExecute = false, WorkingDirectory = start.WorkingDirectory };
        foreach (var key in new[] { "LOTUSSOUND_DATA_DIR", "LOTUSSOUND_FAKE_AUDIO" }) again.Environment[key] = start.Environment[key];
        using var second = Application.Launch(again);
        using var automation = new UIA3Automation();
        try
        {
            var w = FlaUI.Core.Tools.Retry.WhileNull(() => second.GetMainWindow(automation, TimeSpan.FromSeconds(2)), TimeSpan.FromSeconds(60), TimeSpan.FromMilliseconds(500), ignoreException: true).Result!;
            Retry(() => w.FindFirstDescendant(cf => cf.ByAutomationId("Nav_settings")) is { Name: "Settings" } e ? e : null, "english tab");
            Retry(() => w.FindFirstDescendant(cf => cf.ByAutomationId("Nav_help")) is { Name: "Help" } e ? e : null, "english help");
            Thread.Sleep(450);
            Shot(w, Path.Combine(Shots(), "12-english-after-reopen.png"));
        }
        finally { using var p = Process.GetProcessById(second.ProcessId); p.Kill(); p.WaitForExit(10000); }
    });

    [UiFact]
    public void Health_scores_only_verified_checks_runs_the_channel_game_and_saves_a_report() => RunApp(window =>
    {
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("Nav_help")), "nav").Patterns.SelectionItem.Pattern.Select();
        // Ajuda opens on the tour: one card per tab, then the safety promise.
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("GuideStep6")), "guide");
        Assert.NotNull(window.FindFirstDescendant(cf => cf.ByAutomationId("GuideSafety")));
        Thread.Sleep(450);
        Shot(window, Path.Combine(Shots(), "08c-guide.png"));
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("Part_health")), "health").Patterns.SelectionItem.Pattern.Select();
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("HealthScore")) is { } s && s.Name != "—" ? s : null, "score");
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("spatial")) is { Name: "NÃO VERIFICADO" } e ? e : null, "spatial not verified");
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("ChannelStart")), "start").Patterns.Invoke.Pattern.Invoke();
        foreach (var _ in Enumerable.Range(0, 3))
            Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("SideCenter")) is { IsEnabled: true } b ? b : null, "answer").Patterns.Invoke.Pattern.Invoke();
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("ChannelText")) is { } t && t.Name.StartsWith("Tudo saiu no centro") ? t : null, "verdict");
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("HealthReport")), "report").Patterns.Invoke.Pattern.Invoke();
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("HealthReportStatus")) is { } r && r.Name.StartsWith("Laudo salvo") ? r : null, "report saved");
        Thread.Sleep(450);
        Shot(window, Path.Combine(Shots(), "08-health.png"));
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId("Part_drivers")), "drivers").Patterns.SelectionItem.Pattern.Select();
        Thread.Sleep(450);
        Shot(window, Path.Combine(Shots(), "08b-drivers.png"));
    });

    private static void Choose(Window window, string slotId, string role)
    {
        var combo = Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId(slotId)), slotId).AsComboBox();
        combo.Select(role);
    }

    [UiFact]
    public void Every_section_opens_and_shows_its_title() => RunApp(window =>
    {
        var index = 1;
        foreach (var (id, title) in Sections)
        {
            var item = Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId(id)), id);
            if (item.Patterns.SelectionItem.IsSupported) item.Patterns.SelectionItem.Pattern.Select();
            else item.Patterns.Invoke.Pattern.Invoke();
            var shown = Retry(() => window.FindAllDescendants(cf => cf.ByAutomationId("SectionTitle")).FirstOrDefault(e => !e.IsOffscreen && e.Name == title), title);
            Assert.Equal(title, shown.Name);
            Thread.Sleep(450); // let the entrance transition finish before the print
            Shot(window, Path.Combine(Shots(), $"{index++:00}-{id[4..]}.png"));
        }
    });

    /// <summary>Configurações is split in parts (SelectorBar): open one by its AutomationId.</summary>
    private static void Part(AutomationElement window, string id) =>
        Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId(id)), id).Patterns.SelectionItem.Pattern.Select();

    private static AutomationElement Retry(Func<AutomationElement?> find, string what)
    {
        for (var i = 0; i < 40; i++)
        {
            // An element can vanish between finding it and reading it (WinUI re-renders a list): treat that as "not yet".
            try { if (find() is { } found) return found; }
            catch (FlaUI.Core.Exceptions.PropertyNotSupportedException) { }
            catch (System.Runtime.InteropServices.COMException) { }
            Thread.Sleep(150);
        }
        throw new TimeoutException($"Not found: {what}");
    }
}

[Collection("OneAppAtATime")]
public class TrayTests
{
    [UiFact]
    public void Tray_mode_keeps_the_app_hidden_and_idle_and_a_second_launch_shows_it() => ShellTestsAccess.Run((window, app, start) =>
    {
        var nav = ShellTestsAccess.Find(window, "Nav_settings");
        nav.Patterns.SelectionItem.Pattern.Select();
        var toggle = ShellTestsAccess.Find(window, "TrayToggle").AsToggleButton();
        Assert.Equal(FlaUI.Core.Definitions.ToggleState.On, toggle.ToggleState); // on by default (owner, 19/12/2026): closing keeps it in the tray
        // The installed Lotus Sound may own Ctrl+Alt+F12 on this PC: pick another shortcut, it is registered again at once.
        ShellTestsAccess.Find(window, "HotkeyPick").AsComboBox().Select("Ctrl + Alt + F9");
        // Start with Windows (in memory for the dev instance) and the output lock (fake audio, no real device is touched).
        ShellTestsAccess.Find(window, "StartToggle").AsToggleButton().Toggle();
        ShellTestsAccess.Find(window, "LockToggle").AsToggleButton().Toggle();
        var lockState = ShellTestsAccess.Find(window, "LockState");
        for (var i = 0; i < 20 && !lockState.Name.StartsWith("Travada em", StringComparison.Ordinal); i++) Thread.Sleep(150);
        Assert.StartsWith("Travada em: Alto-falantes", lockState.Name);
        Assert.Equal(FlaUI.Core.Definitions.ToggleState.On, ShellTestsAccess.Find(window, "StartToggle").AsToggleButton().ToggleState);
        var hotkey = ShellTestsAccess.Find(window, "HotkeyState");
        for (var i = 0; i < 20 && hotkey.Name != "pronto para usar"; i++) Thread.Sleep(150);
        Thread.Sleep(450);
        ShellTests.Shot(window, Path.Combine(ShellTestsAccess.Shots(), "09-settings-tray-on.png"));
        Assert.Equal("pronto para usar", hotkey.Name);

        // The X hides the window; the process stays, quietly.
        window.Close();
        Thread.Sleep(3000);
        var process = Process.GetProcessById(app.ProcessId);
        Assert.False(process.HasExited);
        Assert.True(window.Properties.IsOffscreen.ValueOrDefault || !window.IsAvailable || process.MainWindowHandle == IntPtr.Zero || !IsVisible(window));
        GC.KeepAlive(process);
        process.Refresh();
        var cpuBefore = process.TotalProcessorTime;
        const int seconds = 30;
        Thread.Sleep(TimeSpan.FromSeconds(seconds));
        process.Refresh();
        var cpu = (process.TotalProcessorTime - cpuBefore).TotalMilliseconds;
        var report = $"Hidden in tray for {seconds} s: CPU {cpu:0} ms ({cpu / (seconds * 10.0 * Environment.ProcessorCount):0.000}% of the machine), " +
                     $"working set {process.WorkingSet64 / 1048576.0:0.0} MB, private {process.PrivateMemorySize64 / 1048576.0:0.0} MB, threads {process.Threads.Count}";
        File.WriteAllText(Path.Combine(ShellTestsAccess.Shots(), "tray-idle-measure.txt"), report);
        Console.WriteLine(report);

        // A second launch hands over to the running one, which shows its window again.
        using (var second = Process.Start(start)!) { Assert.True(second.WaitForExit(15000)); }
        var shown = false;
        for (var i = 0; i < 40 && !shown; i++) { Thread.Sleep(200); shown = IsVisible(window); }
        Assert.True(shown);
    });

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
    private static bool IsVisible(Window window) => IsWindowVisible(window.Properties.NativeWindowHandle.ValueOrDefault);
}

internal static class ShellTestsAccess
{
    public static void Run(Action<Window, Application, ProcessStartInfo> test) => ShellTests.RunApp(test);
    public static string Shots() => ShellTests.Shots();
    public static AutomationElement Find(Window window, string id)
    {
        for (var i = 0; i < 40; i++) { if (window.FindFirstDescendant(cf => cf.ByAutomationId(id)) is { } e) return e; Thread.Sleep(150); }
        throw new TimeoutException($"Not found: {id}");
    }
}
