using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using LotusSound.Core.Abstractions;
using LotusSound.Core.Domain;
using LotusSound.Core.Drivers;
using LotusSound.Core.Localization;

namespace LotusSound.Core.ViewModels;

public sealed record LinkViewModel(string Label, string Url, string AutomationId);

public sealed record PcFactViewModel(string Glyph, string Label, string Value);

public sealed record DriverStepViewModel(
    string Number, string Title, string Effect, CheckState State, string StateText, string Detail, bool HasDetail,
    IReadOnlyList<LinkViewModel> Links, string AutomationId)
{
    public string StateKey => State.ToString();
}

/// <summary>
/// "Drivers" (ADR-007): orientation for a freshly built PC. Reads the PC once when the page opens; opens official pages only.
/// Never downloads, installs or changes a driver.
/// </summary>
public sealed class DriversViewModel(IPcInventoryReader reader, IUiDispatcher ui, ITextCatalog text, IAppLog log) : ObservableObject
{
    private bool loaded;
    private bool isLoading;
    private string? problemText;

    public ObservableCollection<PcFactViewModel> Facts { get; } = [];
    public ObservableCollection<DriverStepViewModel> Steps { get; } = [];
    public IReadOnlyList<LinkViewModel> HelpLinks { get; } =
        DriverGuide.Help.Select((l, i) => new LinkViewModel(text[l.LabelKey], l.Url, $"HelpLink_{i}")).ToList();

    public string Heading => text["Drivers_Heading"];
    public string Tagline => text["Drivers_Tagline"];
    public string HeroKicker => text["Drivers_HeroKicker"];
    public string HeroTitle => text["Drivers_HeroTitle"];
    public string HeroBody => text["Drivers_HeroBody"];
    public string NeverInstalls => text["Drivers_NeverInstalls"];
    public string StepsTitle => text["Drivers_StepsTitle"];
    public string SafetyTitle => text["Drivers_SafetyTitle"];
    public IReadOnlyList<string> SafetyTips { get; } = Enumerable.Range(1, 4).Select(i => text[$"Drivers_Safety_{i}"]).ToList();
    public string HelpTitle => text["Drivers_HelpTitle"];
    public string HealthSoon => text["Help_HealthSoon"];
    public string HelpBody => text["Drivers_HelpBody"];

    public bool IsLoading { get => isLoading; private set => SetProperty(ref isLoading, value); }
    public string? ProblemText { get => problemText; private set { if (SetProperty(ref problemText, value)) OnPropertyChanged(nameof(HasProblem)); } }
    public bool HasProblem => problemText is not null;

    /// <summary>Reads once per app run, when the page is first shown.</summary>
    public async Task ActivateAsync()
    {
        if (loaded) return;
        loaded = true;
        IsLoading = true;
        try
        {
            var pc = await Task.Run(reader.Read);
            ui.Post(() => Fill(pc));
        }
        catch (Exception ex)
        {
            log.Warning("Reading the PC inventory failed", ex);
            ui.Post(() => { ProblemText = text["Drivers_ReadFailed"]; Fill(new PcInventory(null, null, null, null, null, [], [], false)); });
        }
    }

    public void Fill(PcInventory pc)
    {
        Facts.Clear();
        var unknown = text["Drivers_Unknown"];
        var board = Join(pc.BoardMaker is { } m ? ShortMaker(m) : null, pc.BoardModel);
        Facts.Add(new("\uE950", text["Drivers_Fact_Board"], board ?? unknown));
        Facts.Add(new("\uE9D9", text["Drivers_Fact_Cpu"], pc.CpuMaker is { } cpu ? ShortMaker(cpu) : unknown));
        Facts.Add(new("\uE7F4", text["Drivers_Fact_Gpu"], pc.Video.FirstOrDefault(v => !v.Provider.StartsWith("Microsoft", StringComparison.OrdinalIgnoreCase))?.Name
            ?? pc.Video.FirstOrDefault()?.Name ?? unknown));
        Facts.Add(new("\uE7F8", text["Drivers_Fact_Windows"], pc.WindowsVersion ?? unknown));

        Steps.Clear();
        var number = 1;
        foreach (var step in DriverGuide.Build(pc))
        {
            var key = step.Kind.ToString();
            var detail = step.Found is { } d ? text.Format("Drivers_Found", d.Name, d.Provider, d.Version) : "";
            var reason = step.Check.State == CheckState.Ok ? "" : text[$"Drivers_{key}_{step.Check.Reason}"];
            detail = string.Join("\n", new[] { detail, reason }.Where(s => s.Length > 0));
            var links = step.Links.Select((l, i) => new LinkViewModel(LinkLabel(l, pc), l.Url, $"DriverLink_{key}_{i}")).ToList();
            Steps.Add(new(number++.ToString("00"), text[$"Drivers_{key}_Title"], text[$"Drivers_{key}_Effect"], step.Check.State,
                text[CheckResult.TextKey(step.Check.State)], detail, detail.Length > 0, links, $"DriverStep_{key}"));
        }
        IsLoading = false;
    }

    private string LinkLabel(OfficialLink link, PcInventory pc) =>
        link.LabelKey == "Drivers_Link_Board" ? text.Format("Drivers_Link_Board", ShortMaker(pc.BoardMaker ?? "")) : text[link.LabelKey];

    /// <summary>"Gigabyte Technology Co., Ltd." → "Gigabyte"; "AuthenticAMD" → "AMD".</summary>
    public static string ShortMaker(string maker)
    {
        var m = maker.Trim();
        if (m.Contains("AMD", StringComparison.OrdinalIgnoreCase)) return "AMD";
        if (m.Contains("Intel", StringComparison.OrdinalIgnoreCase)) return "Intel";
        if (m.Contains("Micro-Star", StringComparison.OrdinalIgnoreCase)) return "MSI";
        if (m.StartsWith("ASUSTeK", StringComparison.OrdinalIgnoreCase)) return "ASUS";
        var first = m.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? m;
        return first;
    }

    private static string? Join(string? a, string? b) => (a, b) switch
    {
        (null, null) => null,
        (null, _) => b,
        (_, null) => a,
        _ => $"{a} {b}",
    };
}
