using CommunityToolkit.Mvvm.ComponentModel;
using LotusSound.Core.Abstractions;
using LotusSound.Core.Domain;
using LotusSound.Core.Localization;
using LotusSound.Core.Realtek;

namespace LotusSound.Core.ViewModels;

/// <summary>
/// Conexões, part 2 (M4): teach the Realtek switch once, then Usar caixa / Usar fone. Experimental (ADR-003).
/// Every switch is confirmed by the view first and verified by the jacks Windows reports afterwards.
/// </summary>
public sealed class RetaskViewModel(RetaskService service, IUiDispatcher ui, ITextCatalog text, IAppLog log) : ObservableObject
{
    /// <summary>Raised after a switch or a lesson, so the jack list re-reads Windows (a device restart is not always notified).</summary>
    public event EventHandler? Changed;
    private bool available, learned, teaching, busy;
    private OutputTarget? now;
    private string current = "", result = "", resultState = nameof(CheckState.NotVerified), step = "";

    public string Title => text["Retask_Title"];
    public string Badge => text["Retask_Experimental"];
    public string Intro => text["Retask_Intro"];
    public string AutoIntro => text["Retask_AutoIntro"];
    public string AutoLabel => text["Retask_Auto"];
    public string ManualLabel => text["Retask_Manual"];
    public string StartLabel => text["Retask_Start"];
    public string FinishLabel => text["Retask_Finish"];
    public string OpenConsoleLabel => text["Retask_OpenConsole"];
    public string SpeakersLabel => text["Retask_UseSpeakers"];
    public string HeadphonesLabel => text["Retask_UseHeadphones"];
    public string ForgetLabel => text["Retask_Forget"];
    public string CancelLabel => text["Action_Cancel"];
    public string ConfirmTitle => text["Retask_Confirm_Title"];
    public string ConfirmText => text["Retask_Confirm_Text"];
    public string ConfirmLabel => text["Retask_Confirm_Go"];

    public bool IsAvailable { get => available; private set => SetProperty(ref available, value); }
    public bool IsLearned { get => learned; private set { if (SetProperty(ref learned, value)) Raise(); } }
    public bool IsTeaching { get => teaching; private set { if (SetProperty(ref teaching, value)) Raise(); } }
    public bool IsBusy { get => busy; private set { if (SetProperty(ref busy, value)) Raise(); } }
    public bool ShowTeach => !learned && !busy;
    public bool ShowStart => !learned && !teaching && !busy;
    public bool ShowFinish => !learned && teaching && !busy;
    public bool CanTeach => !learned && !busy;
    public bool IsNotLearned => !learned;
    /// <summary>Início: the one-click button, named after where the sound goes next.</summary>
    public string ToggleLabel => text[now == OutputTarget.Speakers ? "Home_ToHeadphones" : now == OutputTarget.Headphones ? "Home_ToSpeakers" : "Home_Toggle"];
    public string ToggleGlyph => now == OutputTarget.Speakers ? "\uE7F6" : "\uE7F5";
    /// <summary>What plays now, read back from the jacks (null = not known yet).</summary>
    public OutputTarget? Now => now;
    public bool ShowSwitch => learned;
    public bool CanSwitch => learned && !busy;
    public string StepText { get => step; private set => SetProperty(ref step, value); }
    public string CurrentText { get => current; private set => SetProperty(ref current, value); }
    public string ResultText { get => result; private set { if (SetProperty(ref result, value)) OnPropertyChanged(nameof(HasResult)); } }
    public bool HasResult => result.Length > 0;
    public string ResultState { get => resultState; private set => SetProperty(ref resultState, value); }

    private void Raise()
    {
        foreach (var p in new[] { nameof(ShowTeach), nameof(ShowStart), nameof(ShowFinish), nameof(ShowSwitch), nameof(CanSwitch), nameof(CanTeach), nameof(IsNotLearned) }) OnPropertyChanged(p);
    }

    public async Task RefreshAsync()
    {
        try
        {
            var device = await service.FindDeviceAsync(CancellationToken.None).ConfigureAwait(false);
            var known = service.Learned;
            var now = known is null ? null : await service.CurrentAsync(CancellationToken.None).ConfigureAwait(false);
            ui.Post(() =>
            {
                IsAvailable = device is not null && service.ConsoleInstalled;
                IsLearned = known is not null;
                if (!IsTeaching) StepText = text["Retask_Step1"];
                CurrentText = known is null ? "" : string.Format(System.Globalization.CultureInfo.GetCultureInfo(text.Language), text["Retask_Now"], NowName(now));
                SetNow(now);
            });
        }
        catch (Exception ex) { log.Warning("Retask: refresh failed", ex); ui.Post(() => IsAvailable = false); }
    }

    public async Task StartTeachingAsync()
    {
        await Run(async () =>
        {
            var r = await service.CaptureAsync(LearnStep.Speakers, CancellationToken.None).ConfigureAwait(false);
            ui.Post(() =>
            {
                if (r.ProblemKey is { } p) { Show(p, CheckState.Failure); return; }
                IsTeaching = true; StepText = text["Retask_Step2"]; ResultText = "";
            });
        });
    }

    public async Task FinishTeachingAsync()
    {
        await Run(async () =>
        {
            var r = await service.CaptureAsync(LearnStep.Headphones, CancellationToken.None).ConfigureAwait(false);
            ui.Post(() =>
            {
                if (r.ProblemKey is { } p) { Show(p, CheckState.Failure); return; }
                IsTeaching = false;
                Show("Retask_Learned", CheckState.Ok, r.ChangedLists);
            });
            await RefreshAsync().ConfigureAwait(false);
        });
    }

    private void SetNow(OutputTarget? value) { now = value; OnPropertyChanged(nameof(ToggleLabel)); OnPropertyChanged(nameof(ToggleGlyph)); OnPropertyChanged(nameof(Now)); }

    /// <summary>Automatic learning: needs the caixa and fone jacks the user declared above. Experimental; the console ends as it was.</summary>
    public Task AutoLearnAsync(string? speakersColor, string? headphonesColor)
    {
        if (speakersColor is null || headphonesColor is null) { Show("Retask_Auto_NeedJacks", CheckState.Warning); return Task.CompletedTask; }
        return Run(async () =>
        {
            ui.Post(() => { ResultText = text["Retask_Auto_Working"]; ResultState = nameof(CheckState.NotVerified); });
            var r = await service.AutoLearnAsync(speakersColor, headphonesColor, CancellationToken.None).ConfigureAwait(false);
            log.Info($"Retask: automatic learning -> {(r.Saved ? "saved" : r.ProblemKey)}");
            ui.Post(() => { if (r.Saved) Show("Retask_Auto_Done", CheckState.Ok); else Show(r.ProblemKey ?? "Retask_Problem_Unexpected", CheckState.Failure); });
            await RefreshAsync().ConfigureAwait(false);
            Changed?.Invoke(this, EventArgs.Empty);
        });
    }

    public void OpenConsole()
    {
        if (!service.OpenConsole()) Show("Retask_Problem_Console_NotInstalled", CheckState.Warning);
    }

    public void Forget()
    {
        service.Forget();
        IsTeaching = false; ResultText = "";
        _ = RefreshAsync();
    }

    public Task UseAsync(OutputTarget target) => Run(async () =>
    {
        ui.Post(() => { ResultText = text["Retask_Working"]; ResultState = nameof(CheckState.NotVerified); });
        var r = await service.SwitchAsync(target, CancellationToken.None).ConfigureAwait(false);
        log.Info($"Retask: {target} -> {r.Status} ({r.Check.State} {r.Check.Reason})");
        ui.Post(() =>
        {
            var state = r.Status switch
            {
                SwitchStatus.Done or SwitchStatus.AlreadyThere => CheckState.Ok,
                SwitchStatus.TooSoon or SwitchStatus.NotLearned or SwitchStatus.DriverChanged => CheckState.NotVerified,
                _ => CheckState.Failure,
            };
            if (r.Status == SwitchStatus.ConsoleProblem) Show($"Retask_Problem_Console_{r.Console}", state);
            else Show($"Retask_Result_{r.Status}", state, NowName(r.Now));
            CurrentText = string.Format(System.Globalization.CultureInfo.GetCultureInfo(text.Language), text["Retask_Now"], NowName(r.Now));
            SetNow(r.Now);
        });
        Changed?.Invoke(this, EventArgs.Empty);
    });

    private string NowName(OutputTarget? now) => now switch
    {
        OutputTarget.Speakers => text["Role_Speakers"],
        OutputTarget.Headphones => text["Role_Headphones"],
        _ => text["Retask_Now_Unknown"],
    };

    private void Show(string key, CheckState state, params object[] args)
    {
        ResultText = args.Length == 0 ? text[key] : string.Format(System.Globalization.CultureInfo.GetCultureInfo(text.Language), text[key], args);
        ResultState = state.ToString();
    }

    private async Task Run(Func<Task> work)
    {
        if (busy) return;
        ui.Post(() => IsBusy = true);
        try { await work().ConfigureAwait(false); }
        catch (Exception ex) { log.Warning("Retask failed", ex); ui.Post(() => Show("Retask_Problem_Unexpected", CheckState.Failure)); }
        finally { ui.Post(() => IsBusy = false); }
    }
}
