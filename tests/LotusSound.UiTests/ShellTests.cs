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

/// <summary>Walks the 7 sections and saves a print of each. Never presses an action button.</summary>
public class ShellTests
{
    private static readonly (string Id, string Title)[] Sections =
    [
        ("Nav_home", "Início"), ("Nav_connections", "Conexões"), ("Nav_mixer", "Mixer"), ("Nav_equalizer", "Equalizador"),
        ("Nav_automation", "Automação"), ("Nav_health", "Saúde"), ("Nav_settings", "Configurações"),
    ];

    private static string AppPath()
    {
        if (Environment.GetEnvironmentVariable("LOTUSSOUND_UI_APP") is { Length: > 0 } given) return given;
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "LotusSound.slnx"))) root = Path.GetDirectoryName(root)!;
        return Directory.GetFiles(Path.Combine(root, "src", "LotusSound.App", "bin"), "LotusSound.App.exe", SearchOption.AllDirectories)
            .Where(p => p.Contains("Debug")).OrderByDescending(File.GetLastWriteTimeUtc).First();
    }

    [UiFact]
    public void Every_section_opens_and_shows_its_title()
    {
        var shots = Environment.GetEnvironmentVariable("LOTUSSOUND_UI_SHOTS") ?? Path.Combine(Path.GetTempPath(), "lotussound-ui");
        Directory.CreateDirectory(shots);
        var data = Path.Combine(Path.GetTempPath(), "lotussound-ui-data", Guid.NewGuid().ToString("N"));
        var exe = AppPath();
        var start = new ProcessStartInfo(exe, "--dev-instance --lang=pt-BR") { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! };
        start.Environment["LOTUSSOUND_DATA_DIR"] = data;
        using var app = Application.Launch(start);
        using var automation = new UIA3Automation();
        try
        {
            var window = FlaUI.Core.Tools.Retry.WhileNull(() => app.GetMainWindow(automation, TimeSpan.FromSeconds(2)), TimeSpan.FromSeconds(60), TimeSpan.FromMilliseconds(500), ignoreException: true).Result;
            Assert.NotNull(window);
            var index = 1;
            foreach (var (id, title) in Sections)
            {
                var item = Retry(() => window.FindFirstDescendant(cf => cf.ByAutomationId(id)), id);
                if (item.Patterns.SelectionItem.IsSupported) item.Patterns.SelectionItem.Pattern.Select();
                else item.Patterns.Invoke.Pattern.Invoke();
                var shown = Retry(() =>
                {
                    var t = window.FindAllDescendants(cf => cf.ByAutomationId("SectionTitle")).FirstOrDefault(e => e.IsOffscreen == false && e.Name == title);
                    return t;
                }, title);
                Assert.Equal(title, shown.Name);
                Thread.Sleep(450); // let the entrance transition finish before the print
                Capture.Element(window).ToFile(Path.Combine(shots, $"{index++:00}-{id[4..]}.png"));
            }
        }
        finally { try { app.Close(); } catch (Exception) { } Thread.Sleep(500); if (!app.HasExited) app.Kill(); }
    }

    private static AutomationElement Retry(Func<AutomationElement?> find, string what)
    {
        for (var i = 0; i < 40; i++) { if (find() is { } found) return found; Thread.Sleep(150); }
        throw new TimeoutException($"Not found: {what}");
    }
}
