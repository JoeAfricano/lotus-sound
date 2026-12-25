using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using LotusSound.Core.Abstractions;
using LotusSound.Core.Domain;
using LotusSound.Core.Journal;
using LotusSound.Core.Localization;
using LotusSound.Core.Maintenance;

namespace LotusSound.Core.ViewModels;

public sealed record HistoryRow(string When, string What, string StateKey, string StateText);
public sealed record RestoreRow(string Title, string StateKey, string StateText, string Detail);

/// <summary>M11 part of Configurações: language, history of changes, Restaurar tudo and updates.</summary>
public sealed class MaintenanceViewModel : ObservableObject
{
    public const string LanguageKey = "ui.language";
    public static readonly string[] Languages = ["", "pt-BR", "en-US"];
    public const string AutoCheckKey = "updates.autocheck", AutoInstallKey = "updates.autoinstall", LastCheckKey = "updates.lastcheck";
    private readonly ISettingsStore store;
    private readonly ITextCatalog text;
    private readonly OperationJournal journal;
    private readonly Func<IReadOnlyList<RestoreStep>> restoreSteps;
    private readonly UpdateService updates;
    private readonly string downloads;
    private int languageIndex;
    private string languageNote = "", updateText = "", updateState = nameof(CheckState.NotVerified), restoreText = "";
    private bool busy;

    public MaintenanceViewModel(ISettingsStore store, ITextCatalog text, OperationJournal journal, Func<IReadOnlyList<RestoreStep>> restoreSteps, UpdateService updates, string downloads)
    {
        this.store = store; this.text = text; this.journal = journal; this.restoreSteps = restoreSteps; this.updates = updates; this.downloads = downloads;
        languageIndex = Math.Max(0, Array.IndexOf(Languages, store.Get(LanguageKey) ?? ""));
        updateText = updates.HasRepository ? text["Maint_Update_Idle"] : text["Maint_Update_no-repository"];
    }

    public ITextCatalog Text => text;
    public IReadOnlyList<string> LanguageOptions => [text["Maint_Lang_Auto"], "Português (Brasil)", "English"];
    public ObservableCollection<HistoryRow> History { get; } = [];
    public ObservableCollection<RestoreRow> RestoreResults { get; } = [];
    public ReleaseInfo? Available { get; private set; }
    public bool HasAvailable => Available is not null;
    public string AvailableTitle => Available is { } r ? string.Format(text["Maint_Update_News"], DisplayTag(r.Tag)) : "";

    /// <summary>"v0.9.3-beta" → "0.9.3 Beta": what people read, never the internal tag (as in the Lotus).</summary>
    public static string DisplayTag(string tag)
    {
        var t = tag.TrimStart('v', 'V');
        var dash = t.IndexOf('-');
        return dash < 0 ? t : t[..dash] + " " + char.ToUpperInvariant(t[dash + 1]) + t[(dash + 2)..];
    }
    /// <summary>The release notes as plain text: markdown marks (#, **, list dashes) are left out.</summary>
    public string AvailableNotes => Available is { } r ? PlainNotes(r.Notes) : "";

    public static string PlainNotes(string markdown) => string.Join("\n", markdown.Replace("\r", "").Split('\n')
        .Select(l => l.TrimEnd())
        .Select(l => l.TrimStart('#', ' ').Replace("**", "").Replace("__", ""))
        .Select(l => l.StartsWith("- ") || l.StartsWith("* ") ? "• " + l[2..] : l)).Trim();
    public bool CanCheck => updates.HasRepository && !busy;
    public bool HasRepository => updates.HasRepository;

    /// <summary>Look for a new version by itself when the app opens (on by default: it only reads the GitHub release page).</summary>
    public bool AutoCheck
    {
        get => store.Get(AutoCheckKey) != "0";
        set { store.Set(AutoCheckKey, value ? "1" : "0"); OnPropertyChanged(); }
    }

    /// <summary>Install a found version by itself (off by default). The SHA-256 check still decides.</summary>
    public bool AutoInstall
    {
        get => store.Get(AutoInstallKey) == "1";
        set { store.Set(AutoInstallKey, value ? "1" : "0"); OnPropertyChanged(); }
    }

    /// <summary>At most one automatic check every 12 hours (as in the Lotus).</summary>
    public bool DueForCheck(DateTimeOffset now) => HasRepository && AutoCheck
        && (!DateTimeOffset.TryParse(store.Get(LastCheckKey), CultureInfo.InvariantCulture, DateTimeStyles.None, out var last) || now - last >= TimeSpan.FromHours(12));

    public int LanguageIndex
    {
        get => languageIndex;
        set
        {
            if (value < 0 || value >= Languages.Length || !SetProperty(ref languageIndex, value)) return;
            store.Set(LanguageKey, Languages[value]);
            LanguageNote = store.Get(LanguageKey) == Languages[value] ? text["Maint_Lang_Next"] : text["Maint_Lang_Failed"];
        }
    }

    public string LanguageNote { get => languageNote; private set => SetProperty(ref languageNote, value); }
    public string UpdateText { get => updateText; private set => SetProperty(ref updateText, value); }
    public string UpdateState { get => updateState; private set => SetProperty(ref updateState, value); }
    public string RestoreText { get => restoreText; private set => SetProperty(ref restoreText, value); }

    /// <summary>The language the app should open in: --lang (tests) > the user's choice > Windows.</summary>
    public static string Resolve(string? argument, string? saved, string windows) =>
        argument is { Length: > 0 } ? argument : saved is { Length: > 0 } && Languages.Contains(saved) ? saved : windows;

    public void LoadHistory(int limit = 40)
    {
        History.Clear();
        foreach (var r in journal.History(limit))
        {
            var (key, state) = r.Status switch
            {
                OperationStatus.Verified => ("Ok", text["State_Ok"]),
                OperationStatus.Failed => ("Failure", text["State_Failure"]),
                OperationStatus.Reverted => ("NotVerified", text["Maint_Hist_Reverted"]),
                OperationStatus.Applied => ("Warning", text["Maint_Hist_Applied"]),
                _ => ("Warning", text["Maint_Hist_Pending"]),
            };
            if (r.Status == OperationStatus.Applied && r.VerificationState == CheckState.Failure) (key, state) = ("Failure", text["State_Failure"]);
            History.Add(new HistoryRow(r.CreatedAt.ToLocalTime().ToString("dd/MM HH:mm", CultureInfo.CurrentCulture), Describe(r), key, state));
        }
    }

    private string Describe(OperationRecord r)
    {
        var module = Optional("Maint_Mod_" + r.Module) ?? r.Module;
        var kind = Optional("Maint_Kind_" + r.Kind);
        return kind is null ? $"{module} · {r.Kind}" : $"{module} · {kind}";
    }

    private string? Optional(string key) { try { return text[key]; } catch (System.Resources.MissingManifestResourceException) { return null; } }

    public IReadOnlyList<string> RestorePlan => restoreSteps().Select(s => text["Maint_Restore_" + s.Key]).ToList();

    public async Task RestoreAsync()
    {
        RestoreResults.Clear();
        var results = await RestoreAll.RunAsync(restoreSteps(), journal, CancellationToken.None);
        foreach (var r in results)
            RestoreResults.Add(new RestoreRow(text["Maint_Restore_" + r.Key], r.Result.State.ToString(), text["State_" + r.Result.State],
                r.Result.Reason is "nothing" ? text["Maint_Restore_Nothing"] : r.Result.State == CheckState.Ok ? text["Maint_Restore_Done"] : r.Result.Reason ?? ""));
        RestoreText = results.All(r => r.Result.State != CheckState.Failure) ? text["Maint_Restore_AllOk"] : text["Maint_Restore_SomeFailed"];
        LoadHistory();
    }

    public async Task CheckAsync()
    {
        busy = true; OnPropertyChanged(nameof(CanCheck));
        UpdateText = text["Maint_Update_Checking"];
        var (result, release) = await updates.CheckAsync(CancellationToken.None);
        if (result.Reason is "available" or "latest") store.Set(LastCheckKey, DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        Available = result.State == CheckState.Warning ? release : null;
        UpdateState = result.State == CheckState.Warning ? "Ok" : result.State.ToString();
        UpdateText = result.Reason switch
        {
            "available" => string.Format(text["Maint_Update_available"], DisplayTag(release!.Tag)),
            "latest" => text["Maint_Update_latest"],
            _ => text["Maint_Update_" + result.Reason],
        };
        busy = false;
        foreach (var n in new[] { nameof(CanCheck), nameof(Available), nameof(HasAvailable), nameof(AvailableTitle), nameof(AvailableNotes) }) OnPropertyChanged(n);
    }

    /// <summary>Downloads and checks the installer; the window runs it only after the user confirms.</summary>
    public async Task<string?> DownloadAsync()
    {
        if (Available is null) return null;
        UpdateText = text["Maint_Update_Downloading"];
        var (result, path) = await updates.DownloadAsync(Available, downloads, CancellationToken.None);
        UpdateState = result.State.ToString();
        UpdateText = text["Maint_Update_" + result.Reason];
        return path;
    }
}
