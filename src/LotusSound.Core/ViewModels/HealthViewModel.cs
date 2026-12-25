using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using LotusSound.Core.Abstractions;
using LotusSound.Core.Audio;
using LotusSound.Core.Connections;
using LotusSound.Core.Domain;
using LotusSound.Core.Eq;
using LotusSound.Core.Health;
using LotusSound.Core.Journal;
using LotusSound.Core.Localization;
using LotusSound.Core.QuickSwitch;
using LotusSound.Core.Realtek;

namespace LotusSound.Core.ViewModels;

public sealed record HealthRow(string Key, string Title, string StateText, string StateKey, string Explain, string Action, string Evidence, string WeightText)
{
    public bool HasEvidence => Evidence.Length > 0;
    public bool HasAction => Action.Length > 0;
}
public sealed record MissionRow(string Title, bool Done)
{
    public string Glyph => Done ? "\uE73E" : "\uE91F";
    public double Opacity => Done ? 1 : 0.6;
}
public sealed record AchievementRow(string Title, string Description, bool Unlocked)
{
    public double Opacity => Unlocked ? 1 : 0.35;
}

/// <summary>Saúde (M10): 9 checks with evidence, score 0–100, missions, achievements, two calibration games and the report.</summary>
public sealed class HealthViewModel : ObservableObject
{
    public const string AchievementsKey = "achievements";
    private static readonly string[] AchievementKeys = ["first-switch", "channels", "abx", "health-100"];
    private readonly IAudioEndpointReader reader;
    private readonly IPortDeclarationStore declarations;
    private readonly ILearnedRetaskStore learned;
    private readonly IApoHost apo;
    private readonly OperationJournal journal;
    private readonly ISettingsStore store;
    private readonly ITextCatalog text;
    private readonly ISoundPlayer player;
    private readonly IAppLog log;
    private readonly TimeProvider clock;
    private readonly IDisconnectStore disconnects;
    private readonly Random random;
    private IReadOnlyList<HealthCheck> checks = [];
    private int? score;
    private string channelText = "", abxText = "";
    private ChannelTest? channel;
    private AbxTest? abx;
    private byte[]? soundA, soundB;

    public HealthViewModel(IAudioEndpointReader reader, IPortDeclarationStore declarations, ILearnedRetaskStore learned, IApoHost apo, OperationJournal journal,
        ISettingsStore store, ITextCatalog text, ISoundPlayer player, IAppLog log, TimeProvider clock, IDisconnectStore disconnects, Random? random = null)
    {
        this.reader = reader; this.declarations = declarations; this.learned = learned; this.apo = apo; this.journal = journal;
        this.disconnects = disconnects;
        this.store = store; this.text = text; this.player = player; this.log = log; this.clock = clock; this.random = random ?? new Random();
        channelText = text["Health_Channels_Intro"];
        abxText = text["Health_Abx_Intro"];
    }

    public ObservableCollection<HealthRow> Rows { get; } = [];
    public ObservableCollection<MissionRow> MissionRows { get; } = [];
    public ObservableCollection<AchievementRow> Achievements { get; } = [];
    public ITextCatalog Text => text;
    public IReadOnlyList<HealthCheck> Checks => checks;

    public int? Score => score;
    public string ScoreText => score is { } s ? s.ToString(CultureInfo.CurrentCulture) : "—";
    public double ScoreValue => score ?? 0;
    public string ScoreCaption => score is null ? text["Health_Score_None"]
        : string.Format(text["Health_Score_Caption"], checks.Count(c => c.Weight > 0 && c.Result.State != CheckState.NotVerified), checks.Count(c => c.Result.State == CheckState.NotVerified));
    public string MissionProgress { get; private set; } = "";
    public double MissionValue { get; private set; }

    public string ChannelText { get => channelText; private set => SetProperty(ref channelText, value); }
    public bool ChannelRunning => channel is { Finished: false };
    public string AbxText { get => abxText; private set => SetProperty(ref abxText, value); }
    public bool AbxRunning => abx is { Finished: false };

    public async Task RefreshAsync()
    {
        HealthInputs inputs;
        try { inputs = await ReadInputsAsync(); }
        catch (Exception ex)
        {
            log.Warning("Health: inputs could not be read", ex);
            inputs = new HealthInputs(null, null, learned.Load() is not null, ApoStatus.Missing, null, journal.History(), false, clock.GetUtcNow());
        }
        checks = HealthChecks.Run(inputs);
        score = HealthChecks.Score(checks);
        Rows.Clear();
        foreach (var c in checks) Rows.Add(Row(c));

        var unlocked = Unlocked();
        if (inputs.Journal.Any(r => r.Module == QuickSwitchService.Module && r.Status == OperationStatus.Verified)) Unlock(unlocked, "first-switch");
        if (score == 100) Unlock(unlocked, "health-100");
        var missions = Missions.From(inputs, unlocked);
        MissionRows.Clear();
        foreach (var m in missions) MissionRows.Add(new MissionRow(text["Health_Mission_" + m.Key], m.Done));
        MissionProgress = string.Format(text["Health_Mission_Progress"], missions.Count(m => m.Done), missions.Count);
        MissionValue = missions.Count(m => m.Done) * 100.0 / missions.Count;
        ShowAchievements(unlocked);
        foreach (var n in new[] { nameof(Score), nameof(ScoreText), nameof(ScoreValue), nameof(ScoreCaption), nameof(MissionProgress), nameof(MissionValue) }) OnPropertyChanged(n);
    }

    private async Task<HealthInputs> ReadInputsAsync()
    {
        var raw = await reader.ReadAsync(CancellationToken.None);
        var snapshot = AudioInterpreter.Interpret(raw, clock.GetUtcNow());
        var plan = ConnectionClassifier.Classify(ConnectionClassifier.PhysicalJacks(snapshot), declarations.Load());
        var status = apo.Detect();
        return new HealthInputs(raw, plan, learned.Load() is not null, status, status.Installed ? apo.ReadOurs() : null, journal.History(),
            store.Get(OutputLockService.EnabledKey) == "1", clock.GetUtcNow(), DisconnectWatcher.Read(store, disconnects, clock.GetUtcNow()));
    }

    private HealthRow Row(HealthCheck c)
    {
        var reason = c.Result.State == CheckState.Ok ? "ok" : c.Result.Reason ?? "";
        var action = text.Resources("Health_Action_" + c.Key + "_" + reason);
        return new HealthRow(c.Key, text["Health_Check_" + c.Key], text["State_" + c.Result.State], c.Result.State.ToString(),
            text.Resources("Health_Explain_" + c.Key + "_" + reason) ?? text["Health_Explain_generic"], action ?? "", c.Evidence,
            c.Weight > 0 ? string.Format(text["Health_Weight"], c.Weight) : text["Health_Informative"]);
    }

    // ---- "De onde veio o som?" ----
    public void StartChannels()
    {
        channel = new ChannelTest(random);
        ChannelText = string.Format(text["Health_Channels_Round"], 1, 3);
        PlayChannel();
        OnPropertyChanged(nameof(ChannelRunning));
    }

    public void PlayChannel() { if (channel?.Current is { } side) player.Play(TestSounds.Wav(TestSounds.Tone(side))); }

    public void AnswerChannel(Side side)
    {
        if (channel is null || channel.Finished) return;
        channel.Answer(side);
        if (!channel.Finished)
        {
            ChannelText = string.Format(text["Health_Channels_Round"], channel.Answers.Count + 1, 3);
            PlayChannel();
        }
        else
        {
            var verdict = channel.Verdict();
            ChannelText = text["Health_Channels_" + verdict];
            if (verdict == ChannelVerdict.Correct) { var u = Unlocked(); Unlock(u, "channels"); ShowAchievements(u); }
            log.Info($"Health: channel test {verdict}");
        }
        OnPropertyChanged(nameof(ChannelRunning));
    }

    // ---- Blind ABX ----
    /// <summary>A = the chosen preset applied in software to pink noise, B = the same noise without it, both at the same level.</summary>
    public void StartAbx(IReadOnlyList<EqBand> bands, string presetName)
    {
        var noise = TestSounds.PinkNoise(1.6, random.Next());
        soundB = TestSounds.Wav(noise);
        soundA = TestSounds.Wav(TestSounds.WithEq(noise, bands));
        abx = new AbxTest(random);
        AbxText = string.Format(text["Health_Abx_Round"], 1, abx.XIsA.Count, presetName);
        OnPropertyChanged(nameof(AbxRunning));
    }

    public void PlayA() { if (soundA is not null) player.Play(soundA); }
    public void PlayB() { if (soundB is not null) player.Play(soundB); }
    public void PlayX() { if (abx is { Finished: false } t && soundA is not null && soundB is not null) player.Play(t.XIsA[t.Round] ? soundA : soundB); }

    public void AnswerAbx(bool saysA)
    {
        if (abx is null || abx.Finished) return;
        abx.Answer(saysA);
        if (!abx.Finished) AbxText = string.Format(text["Health_Abx_Round"], abx.Round + 1, abx.XIsA.Count, "");
        else
        {
            var luck = AbxTest.Luck(abx.Correct, abx.XIsA.Count);
            AbxText = string.Format(text[luck <= 0.05 ? "Health_Abx_Heard" : "Health_Abx_Luck"], abx.Correct, abx.XIsA.Count, (luck * 100).ToString("0.#", CultureInfo.CurrentCulture));
            if (luck <= 0.05) { var u = Unlocked(); Unlock(u, "abx"); ShowAchievements(u); }
            log.Info($"Health: ABX {abx.Correct}/{abx.XIsA.Count}, luck {luck:0.000}");
        }
        OnPropertyChanged(nameof(AbxRunning));
    }

    // ---- Report ----
    public (string Html, string Json) Report(string appVersion, string windowsBuild, IReadOnlyList<string> drivers)
    {
        var context = new HealthReport.Context(clock.GetUtcNow(), appVersion, windowsBuild, drivers, score);
        var rows = checks.Select(c => { var r = Row(c); return (c, r.Title, r.StateText, r.Explain, r.Action); }).ToList();
        return (HealthReport.Html(context, rows, k => text[k]), HealthReport.Json(context, checks));
    }

    private HashSet<string> Unlocked()
    {
        try { return JsonSerializer.Deserialize<HashSet<string>>(store.Get(AchievementsKey) ?? "[]") ?? []; }
        catch (JsonException) { return []; }
    }

    private void Unlock(HashSet<string> set, string key)
    {
        if (set.Add(key)) { store.Set(AchievementsKey, JsonSerializer.Serialize(set)); log.Info($"Achievement unlocked: {key}"); }
    }

    private void ShowAchievements(HashSet<string> unlocked)
    {
        Achievements.Clear();
        foreach (var k in AchievementKeys) Achievements.Add(new AchievementRow(text["Health_Ach_" + k], text["Health_Ach_" + k + "_Desc"], unlocked.Contains(k)));
    }
}

internal static class TextExtensions
{
    /// <summary>Optional text: null when the catalog has no such key (only for the explanation/action variants of each check).</summary>
    public static string? Resources(this ITextCatalog text, string key)
    {
        try { return text[key]; }
        catch (System.Resources.MissingManifestResourceException) { return null; }
    }
}
