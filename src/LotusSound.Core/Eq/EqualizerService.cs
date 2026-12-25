using System.Text.Json;
using LotusSound.Core.Abstractions;
using LotusSound.Core.Domain;
using LotusSound.Core.Journal;

namespace LotusSound.Core.Eq;

/// <summary>An output as Equalizer APO sees it. DeviceMatch goes on the "Device:" line (the endpoint GUID).</summary>
public sealed record ApoDevice(string EndpointId, string Name, bool Registered, bool EnhancementsOn, string DeviceMatch);

/// <summary>What the detector found (method in docs/research/apo-deteccao.md). Problem explains an incomplete install.</summary>
public sealed record ApoStatus(bool Installed, string? ConfigPath, string? Version, IReadOnlyList<ApoDevice> Devices, string? Problem = null, bool IsEngine = false)
{
    public static ApoStatus Missing { get; } = new(false, null, null, []);
}

public enum ApoWriteOutcome { Written, Refused, Failed }

/// <summary>Equalizer APO on this PC: detection, reading and atomic writing of config.txt and LotusSound.txt only.</summary>
public interface IApoHost
{
    ApoStatus Detect();
    string? ReadConfig();
    string? ReadOurs();

    /// <summary>Writes both files atomically (temporary + rename). May ask for administrator once if the folder is protected.</summary>
    Task<ApoWriteOutcome> WriteAsync(string ours, string config, bool mayElevate, CancellationToken cancellation);

    /// <summary>True when the config folder can be written without administrator (needed for the live A/B comparison).</summary>
    bool CanWriteDirectly { get; }

    /// <summary>Proof that sound goes through the equalizer. Equalizer APO cannot tell (spike M7); the Lotus Sound engine can.</summary>
    CheckResult Processing(ApoDevice? device) => CheckResult.NotVerified("cannot-measure");
}

/// <summary>Backends that also apply the engine-only controls (balance, mono, swap) on the next write.</summary>
public interface IEngineExtras
{
    EngineExtras Extras { get; set; }
}

public sealed record EqCheck(string Key, CheckResult Result);

public enum EqApplyOutcome { Applied, NotInstalled, NoConfigFolder, Refused, WriteFailed, VerifyFailed }

/// <summary>
/// Applies a preset through Equalizer APO with the full cycle: before state in the journal, backup copies, atomic write,
/// read back. "Processing active" is never claimed (spike M7): the configuration is verified, the sound is not.
/// </summary>
public sealed class EqualizerService(IApoHost apo, OperationJournal journal, IAppLog log, string backupsFolder)
{
    public const string Module = "equalizer";
    private Guid? lastOperation;
    private (string? Ours, string? Config) lastBefore;

    public bool CanUndo => lastOperation is not null;

    public async Task<EqApplyOutcome> ApplyAsync(EqPreset preset, ApoDevice? device, CancellationToken cancellation, bool mayElevate = true)
    {
        var status = apo.Detect();
        if (!status.Installed) return EqApplyOutcome.NotInstalled;
        if (status.ConfigPath is null) return EqApplyOutcome.NoConfigFolder;
        var beforeOurs = apo.ReadOurs();
        var beforeConfig = apo.ReadConfig() ?? "";
        var ours = ApoConfig.Build(preset, device?.DeviceMatch);
        var config = ApoConfig.WithInclude(beforeConfig);
        var op = journal.Begin(new OperationDraft(Module, "apply-preset", device?.EndpointId ?? "all",
            Json(new { preset = preset.Name, ours = beforeOurs, config = beforeConfig })));
        Backup(op.Id, beforeOurs, beforeConfig);
        if (config.Length < beforeConfig.Length) log.Warning($"Equalizer: new config.txt is smaller than the old one ({config.Length} < {beforeConfig.Length})");

        var outcome = await apo.WriteAsync(ours, config, mayElevate, cancellation);
        if (outcome != ApoWriteOutcome.Written)
        {
            journal.MarkFailed(op.Id, outcome.ToString());
            return outcome == ApoWriteOutcome.Refused ? EqApplyOutcome.Refused : EqApplyOutcome.WriteFailed;
        }
        journal.MarkApplied(op.Id, Json(new { preset = preset.Name, ours, config }));
        var readOurs = apo.ReadOurs(); var readConfig = apo.ReadConfig() ?? "";
        var ok = readOurs == ours && ApoConfig.HasInclude(readConfig) && ApoConfig.IsValid(readOurs);
        journal.RecordVerification(op.Id, ok ? CheckResult.Ok("files read back") : CheckResult.Failure("read back differs"), null);
        if (!ok) return EqApplyOutcome.VerifyFailed;
        lastOperation = op.Id; lastBefore = (beforeOurs, beforeConfig);
        log.Info($"Equalizer: preset '{preset.Name}' written for {device?.Name ?? "all"}");
        return EqApplyOutcome.Applied;
    }

    /// <summary>Undo only the last apply: both files go back to what they were (our file empty if it did not exist).</summary>
    public async Task<bool> UndoAsync(CancellationToken cancellation)
    {
        if (lastOperation is not { } id) return false;
        var outcome = await apo.WriteAsync(lastBefore.Ours ?? "# Lotus Sound: desligado\n", lastBefore.Config ?? "", mayElevate: true, cancellation);
        if (outcome != ApoWriteOutcome.Written) return false;
        journal.MarkReverted(id);
        lastOperation = null;
        return true;
    }

    /// <summary>Restaurar tudo: takes Lotus Sound out of Equalizer APO (our Include line leaves config.txt; our file says "off"). Journaled and read back.</summary>
    public async Task<CheckResult> RemoveAsync(CancellationToken cancellation)
    {
        var status = apo.Detect();
        if (!status.Installed || status.ConfigPath is null) return CheckResult.Ok("nothing");
        var beforeConfig = apo.ReadConfig() ?? "";
        if (!ApoConfig.HasInclude(beforeConfig)) return CheckResult.Ok("nothing");
        var beforeOurs = apo.ReadOurs();
        var op = journal.Begin(new OperationDraft(Module, "remove", "all", Json(new { ours = beforeOurs, config = beforeConfig })));
        Backup(op.Id, beforeOurs, beforeConfig);
        var config = ApoConfig.WithoutInclude(beforeConfig);
        var outcome = await apo.WriteAsync(Off, config, mayElevate: true, cancellation);
        if (outcome != ApoWriteOutcome.Written) { journal.MarkFailed(op.Id, outcome.ToString()); return CheckResult.Failure(outcome == ApoWriteOutcome.Refused ? "refused" : "write-failed"); }
        journal.MarkApplied(op.Id, Json(new { ours = Off, config }));
        var ok = !ApoConfig.HasInclude(apo.ReadConfig() ?? "");
        journal.RecordVerification(op.Id, ok ? CheckResult.Ok("include removed") : CheckResult.Failure("include still there"), null);
        lastOperation = null;
        return ok ? CheckResult.Ok("removed") : CheckResult.Failure("verify-failed");
    }

    private const string Off = "# Lotus Sound: desligado\n";

    /// <summary>A/B: writes either the preset or a flat file whose preamp matches the preset's loudness. Only without administrator.</summary>
    public async Task<bool> CompareAsync(EqPreset preset, ApoDevice? device, bool withEq, CancellationToken cancellation)
    {
        if (!apo.CanWriteDirectly) return false;
        var config = ApoConfig.WithInclude(apo.ReadConfig() ?? "");
        var loudness = EqMath.LoudnessChange(preset.Bands, preset.EffectivePreamp);
        var ours = withEq ? ApoConfig.Build(preset, device?.DeviceMatch) : ApoConfig.Build(preset, device?.DeviceMatch, preampOverride: Math.Round(loudness, 1), bypass: true);
        return await apo.WriteAsync(ours, config, mayElevate: false, cancellation) == ApoWriteOutcome.Written;
    }

    /// <summary>The APO watch (prompt 7.5): every item has a state; processing is always NOT VERIFIED.</summary>
    public IReadOnlyList<EqCheck> Checks(ApoDevice? device)
    {
        var status = apo.Detect();
        var list = new List<EqCheck>();
        if (!status.Installed)
        {
            list.Add(new("installed", CheckResult.NotVerified("not-installed")));
            return list;
        }
        list.Add(new("installed", status.ConfigPath is null ? CheckResult.Warning("no-config-path") : CheckResult.Ok(status.Version)));
        list.Add(new("registered", device is null ? CheckResult.NotVerified("no-device") : device.Registered ? CheckResult.Ok() : CheckResult.Failure("not-registered")));
        list.Add(new("enhancements", device is null ? CheckResult.NotVerified("no-device") : device.EnhancementsOn ? CheckResult.Ok() : CheckResult.Failure("enhancements-off")));
        var config = apo.ReadConfig();
        list.Add(new("include", config is null ? CheckResult.NotVerified("no-config") : ApoConfig.HasInclude(config) ? CheckResult.Ok() : CheckResult.Warning("no-include")));
        var ours = apo.ReadOurs();
        list.Add(new("file", ours is null ? CheckResult.NotVerified("no-file") : ApoConfig.IsValid(ours) ? CheckResult.Ok() : CheckResult.Failure("invalid-file")));
        list.Add(new("processing", apo.Processing(device)));
        return list;
    }

    private void Backup(Guid id, string? ours, string config)
    {
        try
        {
            var folder = Path.Combine(backupsFolder, "apo", $"{DateTime.Now:yyyy-MM-dd_HHmmss}_{id.ToString("N")[..8]}");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "config.txt"), config);
            if (ours is not null) File.WriteAllText(Path.Combine(folder, ApoConfig.FileName), ours);
        }
        catch (Exception ex) { log.Warning("Equalizer: backup copy failed (the journal still has the before state)", ex); }
    }

    private static string Json(object value) => JsonSerializer.Serialize(value);
}
