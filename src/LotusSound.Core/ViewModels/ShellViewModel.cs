using CommunityToolkit.Mvvm.ComponentModel;
using LotusSound.Core.Domain;
using LotusSound.Core.Journal;
using LotusSound.Core.Localization;

namespace LotusSound.Core.ViewModels;

/// <summary>The 7 sections of the master prompt (section 10) plus Drivers (ADR-007). Adding one needs an ADR.</summary>
public static class Sections
{
    public const string Home = "home", Drivers = "drivers", Connections = "connections", Mixer = "mixer", Equalizer = "equalizer",
        Automation = "automation", Health = "health", Settings = "settings";
    public static readonly IReadOnlyList<(string Key, string Glyph, string Milestone)> All =
    [
        (Home, "", "M1"),
        (Drivers, "\uE90F", "M5"),
        (Connections, "", "M2"),
        (Mixer, "", "M6"),
        (Equalizer, "", "M8"),
        (Automation, "", "M9"),
        (Health, "", "M10"),
        (Settings, "", "M11"),
    ];
}

public sealed class SectionViewModel(string key, string glyph, string title, string subtitle, string body, string milestone, string status)
{
    public string Key { get; } = key;
    public string Glyph { get; } = glyph;
    public string Title { get; } = title;
    public string Subtitle { get; } = subtitle;
    public string Body { get; } = body;
    public string Milestone { get; } = milestone;
    public string Status { get; } = status;
    public string AutomationId => "Nav_" + Key;
    public bool IsHome => Key == Sections.Home;
}

public sealed class ShellViewModel : ObservableObject
{
    private SectionViewModel selected;
    private string? interruptedNotice;

    public ShellViewModel(ITextCatalog text, OperationJournal journal, DateTimeOffset processStart, string displayVersion)
    {
        Text = text;
        Items = Sections.All.Select(s => new SectionViewModel(s.Key, s.Glyph,
            text[$"Section_{s.Key}_Title"], text[$"Section_{s.Key}_Subtitle"], text[$"Section_{s.Key}_Body"],
            text.Format("Section_Milestone", text[$"Milestone_{s.Milestone}"]), text["Status_InDevelopment"])).ToList();
        selected = Items[0];
        VersionLabel = text.Format("App_Version", displayVersion);
        StateOk = text[CheckResult.TextKey(CheckState.Ok)];
        StateWarning = text[CheckResult.TextKey(CheckState.Warning)];
        StateFailure = text[CheckResult.TextKey(CheckState.Failure)];
        StateNotVerified = text[CheckResult.TextKey(CheckState.NotVerified)];
        var interrupted = journal.FindInterrupted(processStart);
        if (interrupted.Count > 0) interruptedNotice = text.Format("Journal_Interrupted", interrupted.Count);
    }

    public ITextCatalog Text { get; }
    public IReadOnlyList<SectionViewModel> Items { get; }
    public string AppName => Text["App_Name"];
    public string VersionLabel { get; }
    public string StateOk { get; }
    public string StateWarning { get; }
    public string StateFailure { get; }
    public string StateNotVerified { get; }
    public string StatesLegendTitle => Text["States_Legend"];

    public SectionViewModel Selected
    {
        get => selected;
        set => SetProperty(ref selected, value);
    }

    public string? InterruptedNotice => interruptedNotice;
    public bool HasInterrupted => interruptedNotice is not null;

    public SectionViewModel Find(string key) => Items.First(i => i.Key == key);
}
