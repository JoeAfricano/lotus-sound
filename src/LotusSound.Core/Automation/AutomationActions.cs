using LotusSound.Core.Abstractions;
using LotusSound.Core.Domain;
using LotusSound.Core.Eq;
using LotusSound.Core.Mixer;
using LotusSound.Core.QuickSwitch;
using LotusSound.Core.ViewModels;

namespace LotusSound.Core.Automation;

/// <summary>
/// What a rule can do, through the same services as the screens (each one already verifies by reading back).
/// Never asks for administrator: an equalizer that needs it is reported as a WARNING instead.
/// </summary>
public sealed class AutomationActions(QuickSwitchService quick, IAudioSessionBackend sessions, EqualizerService equalizer, IApoHost apo,
    ISettingsStore store, Func<string, string> text) : IAutomationActions
{
    public async Task<CheckResult> RunAsync(AutomationAction action, CancellationToken cancellation)
    {
        switch (action.Kind)
        {
            case ActionKind.ActivateOutput:
            {
                var target = (await quick.TargetsAsync(cancellation)).FirstOrDefault(t => t.Key == action.Target);
                if (target is null) return CheckResult.NotVerified("output-not-present");
                var r = await quick.SwitchAsync(target, cancellation);
                return r.Status is QuickSwitchStatus.Done or QuickSwitchStatus.AlreadyThere ? CheckResult.Ok(target.Name) : CheckResult.Failure(r.Status.ToString());
            }
            case ActionKind.AppVolume:
            case ActionKind.GroupVolume:
            {
                var list = await sessions.ReadAsync(cancellation);
                var chosen = action.Kind == ActionKind.AppVolume
                    ? list.Where(s => string.Equals(s.ProcessName, action.Target, StringComparison.OrdinalIgnoreCase)).ToList()
                    : list.Where(s => SessionGrouper.Classify(s, store.Get).ToString() == action.Target).ToList();
                if (chosen.Count == 0) return CheckResult.NotVerified("nothing-playing");
                var ok = true;
                foreach (var s in chosen) ok &= await sessions.SetVolumeAsync(s.Key, Math.Clamp(action.Value, 0, 100) / 100f, cancellation);
                return ok ? CheckResult.Ok($"{chosen.Count}") : CheckResult.Failure("volume-not-confirmed");
            }
            case ActionKind.EqPreset:
            {
                var presets = EqPresets.BuiltIn(text).Concat(EqFile.LoadList(store.Get(EqualizerViewModel.PresetsKey)));
                if (presets.FirstOrDefault(p => p.Id == action.Target) is not { } preset) return CheckResult.Failure("unknown-preset");
                var status = apo.Detect();
                if (!status.Installed) return CheckResult.NotVerified("apo-not-installed");
                var device = status.Devices.FirstOrDefault(d => d.EndpointId == store.Get(EqualizerViewModel.DeviceKey));
                var outcome = await equalizer.ApplyAsync(preset, device, cancellation, mayElevate: false);
                return outcome switch
                {
                    EqApplyOutcome.Applied => CheckResult.Ok(preset.Name),
                    EqApplyOutcome.Refused => CheckResult.Warning("needs-admin"),
                    _ => CheckResult.Failure(outcome.ToString()),
                };
            }
            default:
                return CheckResult.Failure("unsupported");
        }
    }
}
