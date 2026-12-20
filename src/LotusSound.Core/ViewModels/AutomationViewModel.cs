using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using LotusSound.Core.Abstractions;
using LotusSound.Core.Automation;
using LotusSound.Core.Domain;
using LotusSound.Core.Localization;

namespace LotusSound.Core.ViewModels;

public sealed class RuleRowViewModel(AutomationViewModel owner, AutomationRule rule, string summary) : ObservableObject
{
    public AutomationRule Rule { get; private set; } = rule;
    public string Name => Rule.Name;
    public string Summary { get; } = summary;
    public string AutomationId => "Rule_" + Rule.Id;
    public bool IsPaused => owner.IsPaused(Rule.Id);
    public string PausedText => owner.Text["Auto_Paused"];
    public string ResumeText => owner.Text["Auto_Resume"];

    public bool Enabled
    {
        get => Rule.Enabled;
        set { if (value != Rule.Enabled) { Rule = Rule with { Enabled = value }; owner.Save(); OnPropertyChanged(); } }
    }

    internal void Refresh() => OnPropertyChanged(nameof(IsPaused));
}

public sealed record RunRow(string When, string Text, string StateKey, string StateText);

/// <summary>Automação (M9) in Configurações: off by default, runs only with tray mode on, rules and profiles editable, example rules off.</summary>
public sealed class AutomationViewModel : ObservableObject
{
    private readonly AutomationEngine engine;
    private readonly ISettingsStore store;
    private readonly ITextCatalog text;
    private readonly Func<bool> trayOn;
    private List<AutomationProfile> profiles;
    private bool enabled;
    private string newName = "", newTrigger = "", newTarget = "";
    private int newTriggerKind, newActionKind, newValue = 100;

    public AutomationViewModel(AutomationEngine engine, ISettingsStore store, ITextCatalog text, Func<bool> trayOn)
    {
        this.engine = engine; this.store = store; this.text = text; this.trayOn = trayOn;
        profiles = AutomationStore.Load<AutomationProfile>(store.Get(AutomationStore.ProfilesKey));
        if (profiles.Count == 0) profiles = [.. AutomationStore.DefaultProfiles(k => text[k])];
        var rules = AutomationStore.Load<AutomationRule>(store.Get(AutomationStore.RulesKey));
        if (store.Get(AutomationStore.RulesKey) is null) rules = [.. AutomationStore.ExampleRules(k => text[k])];
        foreach (var r in rules) Rules.Add(new RuleRowViewModel(this, r, Describe(r)));
        enabled = store.Get(AutomationStore.EnabledKey) == "1";
        TriggerNames = Enum.GetNames<TriggerKind>().Select(n => text["Auto_Trigger_" + n]).ToList();
        ActionNames = Enum.GetNames<ActionKind>().Select(n => text["Auto_Action_" + n]).ToList();
        engine.Ran += (_, run) => Runs.Insert(0, Row(run));
        Apply();
    }

    public ObservableCollection<RuleRowViewModel> Rules { get; } = [];
    public ObservableCollection<RunRow> Runs { get; } = [];
    public IReadOnlyList<AutomationProfile> Profiles => profiles;
    public IReadOnlyList<string> TriggerNames { get; }
    public IReadOnlyList<string> ActionNames { get; }
    public ITextCatalog Text => text;
    public string OnLabel => text["Settings_On"];
    public string OffLabel => text["Settings_Off"];

    /// <summary>Master switch (off by default). With tray mode off nothing runs, and the card says why.</summary>
    public bool Enabled
    {
        get => enabled;
        set
        {
            if (!SetProperty(ref enabled, value)) return;
            store.Set(AutomationStore.EnabledKey, value ? "1" : "0");
            Apply();
        }
    }

    public bool Running => enabled && trayOn();
    public string StateText => !enabled ? text["Auto_State_Off"] : trayOn() ? text["Auto_State_On"] : text["Auto_State_NeedsTray"];
    public string StateKey => !enabled ? "NotVerified" : trayOn() ? "Ok" : "Warning";

    public string NewName { get => newName; set => SetProperty(ref newName, value); }
    public int NewTriggerKind { get => newTriggerKind; set => SetProperty(ref newTriggerKind, value); }
    public string NewTrigger { get => newTrigger; set => SetProperty(ref newTrigger, value); }
    public int NewActionKind { get => newActionKind; set => SetProperty(ref newActionKind, value); }
    public string NewTarget { get => newTarget; set => SetProperty(ref newTarget, value); }
    public int NewValue { get => newValue; set => SetProperty(ref newValue, Math.Clamp(value, 0, 100)); }
    public string EditorStatus { get; private set; } = "";

    /// <summary>The tray mode changed (Configurações): re-evaluate whether rules can run.</summary>
    public void Apply()
    {
        engine.Enabled = Running;
        engine.Load(Rules.Select(r => r.Rule).ToList(), profiles);
        OnPropertyChanged(nameof(Running)); OnPropertyChanged(nameof(StateText)); OnPropertyChanged(nameof(StateKey));
        foreach (var r in Rules) r.Refresh();
    }

    internal bool IsPaused(string id) => engine.Paused.Contains(id);

    public void Resume(RuleRowViewModel row) { engine.Resume(row.Rule.Id); row.Refresh(); }

    public async Task ActivateProfileAsync(string id) => await engine.ActivateProfileAsync(id, CancellationToken.None);

    public bool AddRule()
    {
        var trigger = (TriggerKind)newTriggerKind;
        var action = (ActionKind)newActionKind;
        if (string.IsNullOrWhiteSpace(newTarget) || (trigger != TriggerKind.DefaultChanged && string.IsNullOrWhiteSpace(newTrigger)))
        {
            EditorStatus = text["Auto_Editor_Missing"];
            OnPropertyChanged(nameof(EditorStatus));
            return false;
        }
        var rule = new AutomationRule("user-" + Guid.NewGuid().ToString("N")[..8], string.IsNullOrWhiteSpace(newName) ? text["Auto_Editor_Unnamed"] : newName.Trim(),
            true, 0, new Trigger(trigger, string.IsNullOrWhiteSpace(newTrigger) ? "*" : newTrigger.Trim()), [new AutomationAction(action, newTarget.Trim(), newValue)]);
        Rules.Add(new RuleRowViewModel(this, rule, Describe(rule)));
        Save();
        NewName = ""; NewTrigger = ""; NewTarget = "";
        EditorStatus = string.Format(text["Auto_Editor_Added"], rule.Name);
        OnPropertyChanged(nameof(EditorStatus));
        return true;
    }

    public void Remove(RuleRowViewModel row)
    {
        Rules.Remove(row);
        Save();
    }

    internal void Save()
    {
        store.Set(AutomationStore.RulesKey, AutomationStore.Save(Rules.Select(r => r.Rule)));
        store.Set(AutomationStore.ProfilesKey, AutomationStore.Save(profiles));
        Apply();
    }

    private string Describe(AutomationRule r)
    {
        var target = r.Trigger.Target == "@game" ? text["Auto_AnyGame"] : r.Trigger.Target == "*" ? text["Auto_Any"] : r.Trigger.Target;
        var actions = string.Join(", ", r.Actions.Select(a => a.Kind switch
        {
            ActionKind.ActivateProfile => string.Format(text["Auto_Do_Profile"], profiles.FirstOrDefault(p => p.Id == a.Target)?.Name ?? a.Target),
            ActionKind.ActivateOutput => string.Format(text["Auto_Do_Output"], a.Target switch { "realtek:Headphones" => text["Auto_Headphones"], "realtek:Speakers" => text["Auto_Speakers"], _ => a.Target }),
            ActionKind.AppVolume or ActionKind.GroupVolume => string.Format(text["Auto_Do_Volume"], a.Target, a.Value),
            ActionKind.EqPreset => string.Format(text["Auto_Do_Eq"], a.Target),
            _ => a.Kind.ToString(),
        }));
        return string.Format(text["Auto_Rule_Summary"], text["Auto_Trigger_" + r.Trigger.Kind], target, actions);
    }

    private RunRow Row(AutomationRun run) => new(run.At.ToLocalTime().ToString("HH:mm:ss", CultureInfo.CurrentCulture), $"{run.RuleName} · {run.What}",
        run.Result.State.ToString(), text["State_" + run.Result.State] + (run.Result.Reason is { } why && run.Result.State != CheckState.Ok ? " · " + why : ""));
}
