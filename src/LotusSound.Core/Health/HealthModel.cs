using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using LotusSound.Core.Audio;
using LotusSound.Core.Connections;
using LotusSound.Core.Domain;
using LotusSound.Core.Eq;
using LotusSound.Core.Journal;

namespace LotusSound.Core.Health;

/// <summary>Everything the checks look at, read before (no check reads Windows by itself, so all of them are tested).</summary>
public sealed record HealthInputs(RawSnapshot? Raw, ConnectionPlan? Plan, bool SwitchLearned, ApoStatus Apo, string? OurApoFile,
    IReadOnlyList<OperationRecord> Journal, bool LockOn, DateTimeOffset Now, DisconnectWatch? Disconnects = null);

/// <summary>One check: state with reason, the raw evidence, and its weight in the score (0 = informative).</summary>
public sealed record HealthCheck(string Key, CheckResult Result, string Evidence, int Weight);

/// <summary>
/// The 9 checks of prompt 7.7 and the score of section 8. Weights (documented and tested): connections 25, equalizer 20, Bluetooth 15,
/// stable default 15, disconnections 10, enhancements 10, sample rates 5; spatial audio and exclusive mode are informative (0).
/// </summary>
public static class HealthChecks
{
    public static readonly IReadOnlyDictionary<string, int> Weights = new Dictionary<string, int>
    {
        ["connections"] = 25, ["eq"] = 20, ["bluetooth"] = 15, ["default"] = 15, ["disconnects"] = 10, ["enhancements"] = 10, ["rates"] = 5, ["spatial"] = 0, ["exclusive"] = 0,
    };

    public static IReadOnlyList<HealthCheck> Run(HealthInputs i) =>
    [
        Connections(i), Eq(i), Bluetooth(i), Default(i),
        DisconnectsCheck(i),
        Enhancements(i), Rates(i),
        new("spatial", CheckResult.NotVerified("no-supported-api"), "", 0),
        new("exclusive", CheckResult.NotVerified("not-read"), "", 0),
    ];

    private static HealthCheck Connections(HealthInputs i)
    {
        var w = Weights["connections"];
        if (i.Plan is null) return new("connections", CheckResult.NotVerified("no-reading"), "", w);
        var evidence = $"case={i.Plan.Case}; learned={i.SwitchLearned}";
        return new("connections", i.Plan.Case switch
        {
            ConnectionCase.Incomplete => CheckResult.Warning("declare"),
            ConnectionCase.SameDevice when !i.SwitchLearned => CheckResult.Warning("teach"),
            ConnectionCase.NoDetection => CheckResult.NotVerified("no-detection"),
            _ => CheckResult.Ok(),
        }, evidence, w);
    }

    private static HealthCheck Eq(HealthInputs i)
    {
        var w = Weights["eq"];
        if (!i.Apo.Installed) return new("eq", CheckResult.NotVerified("apo-missing"), "", w);
        var evidence = $"apo={i.Apo.Version}; registered={i.Apo.Devices.Count(d => d.Registered)}; file={(i.OurApoFile is null ? "none" : "present")}";
        if (!i.Apo.Devices.Any(d => d.Registered)) return new("eq", CheckResult.Failure("apo-no-device"), evidence, w);
        return new("eq", i.OurApoFile is not null && ApoConfig.IsValid(i.OurApoFile) ? CheckResult.Ok() : CheckResult.Warning("eq-not-set"), evidence, w);
    }

    private static HealthCheck DisconnectsCheck(HealthInputs i)
    {
        var w = Weights["disconnects"];
        if (i.Disconnects is not { } d) return new("disconnects", CheckResult.NotVerified("not-watched"), "", w);
        var evidence = string.Join("; ", d.Last24h.GroupBy(e => e.Device).Select(g => $"{g.Key} ×{g.Count()}"));
        evidence = $"24h={d.Last24h.Count}; since={d.Since:yyyy-MM-dd HH:mm}" + (evidence.Length > 0 ? "; " + evidence : "");
        return new("disconnects", d.Last24h.Count >= Health.Disconnects.Frequent ? CheckResult.Warning("frequent") : CheckResult.Ok(), evidence, w);
    }

    private static HealthCheck Enhancements(HealthInputs i)
    {
        var w = Weights["enhancements"];
        if (!i.Apo.Installed) return new("enhancements", CheckResult.NotVerified("apo-missing"), "", w);
        var off = i.Apo.Devices.Where(d => d.Registered && !d.EnhancementsOn).Select(d => d.Name).ToList();
        return new("enhancements", off.Count > 0 ? CheckResult.Failure("enhancements-off") : CheckResult.Ok(), string.Join("; ", off), w);
    }

    /// <summary>Bluetooth headsets show a second, "Hands-Free" output: mono, call quality. A warning only when that one is the default.</summary>
    private static HealthCheck Bluetooth(HealthInputs i)
    {
        var w = Weights["bluetooth"];
        if (i.Raw is null) return new("bluetooth", CheckResult.NotVerified("no-reading"), "", w);
        static bool HandsFree(RawEndpoint e) => $"{e.Name} {e.AdapterName}".Contains("Hands-Free", StringComparison.OrdinalIgnoreCase)
            || $"{e.Name} {e.AdapterName}".Contains("Headset", StringComparison.OrdinalIgnoreCase) && $"{e.AdapterName}".Contains("Bluetooth", StringComparison.OrdinalIgnoreCase);
        var active = i.Raw.Endpoints.Where(e => e.State == 1).ToList();
        var hf = active.Where(HandsFree).ToList();
        if (hf.Count == 0) return new("bluetooth", CheckResult.NotVerified("no-bluetooth"), "", w);
        var defaultHf = hf.FirstOrDefault(e => e.Id == i.Raw.DefaultId);
        var stereo = active.Where(e => !HandsFree(e)).ToList();
        return new("bluetooth", defaultHf is not null && stereo.Count > 0 ? CheckResult.Warning("hands-free-default") : CheckResult.Ok(),
            string.Join("; ", hf.Select(e => e.Name)), w);
    }

    private static HealthCheck Rates(HealthInputs i)
    {
        var w = Weights["rates"];
        var rates = i.Raw?.Endpoints.Where(e => e.State == 1 && e.SampleRate is not null).Select(e => (e.Name, Rate: e.SampleRate!.Value)).ToList() ?? [];
        if (rates.Count == 0) return new("rates", CheckResult.NotVerified("unavailable"), "", w);
        var evidence = string.Join("; ", rates.Select(r => $"{r.Name} {r.Rate} Hz"));
        return new("rates", rates.Select(r => r.Rate).Distinct().Count() > 1 ? CheckResult.Warning("rates-differ") : CheckResult.Ok(), evidence, w);
    }

    /// <summary>Only observable with the output lock on: every return it made is a default that changed by itself.</summary>
    private static HealthCheck Default(HealthInputs i)
    {
        var w = Weights["default"];
        if (!i.LockOn) return new("default", CheckResult.NotVerified("not-watched"), "", w);
        var count = i.Journal.Count(r => r.Module == "output-lock" && i.Now - r.CreatedAt < TimeSpan.FromHours(24));
        return new("default", count > 0 ? CheckResult.Warning("changed-by-itself") : CheckResult.Ok(), $"24h={count}", w);
    }

    /// <summary>0–100 over the checks that were verified; NOT VERIFIED neither adds nor subtracts. Null when nothing was verified.</summary>
    public static int? Score(IReadOnlyList<HealthCheck> checks)
    {
        var counted = checks.Where(c => c.Weight > 0 && c.Result.State != CheckState.NotVerified).ToList();
        var total = counted.Sum(c => c.Weight);
        if (total == 0) return null;
        var got = counted.Sum(c => c.Result.State switch { CheckState.Ok => c.Weight, CheckState.Warning => c.Weight / 2.0, _ => 0 });
        return (int)Math.Round(got / total * 100);
    }
}

/// <summary>Missions derived from real progress (section 8), achievements kept locally.</summary>
public sealed record Mission(string Key, bool Done);

public static class Missions
{
    public static IReadOnlyList<Mission> From(HealthInputs i, IReadOnlySet<string> achievements) =>
    [
        new("declare", i.Plan is { Case: not ConnectionCase.Incomplete }),
        new("teach", i.SwitchLearned || i.Plan is { Case: ConnectionCase.SeparateDevices }),
        new("switch", i.Journal.Any(r => r.Module == "quick-switch" && r.Status == OperationStatus.Verified)),
        new("eq", i.Journal.Any(r => r.Module == Eq.EqualizerService.Module && r.Status == OperationStatus.Verified)),
        new("channels", achievements.Contains("channels")),
        new("abx", achievements.Contains("abx")),
    ];
}

/// <summary>Laudo: HTML (Lotus identity) and JSON with date, app version, Windows build, drivers and every check.</summary>
public static class HealthReport
{
    public sealed record Context(DateTimeOffset At, string AppVersion, string WindowsBuild, IReadOnlyList<string> Drivers, int? Score);

    public static string Json(Context c, IReadOnlyList<HealthCheck> checks) => JsonSerializer.Serialize(new
    {
        date = c.At.ToString("O", CultureInfo.InvariantCulture), appVersion = c.AppVersion, windowsBuild = c.WindowsBuild, drivers = c.Drivers, score = c.Score,
        checks = checks.Select(x => new { key = x.Key, state = x.Result.State.ToString(), reason = x.Result.Reason, evidence = x.Evidence, weight = x.Weight }),
    }, new JsonSerializerOptions { WriteIndented = true });

    public static string Html(Context c, IReadOnlyList<(HealthCheck Check, string Title, string State, string Explain, string Action)> rows, Func<string, string> text)
    {
        static string E(string? s) => WebUtility.HtmlEncode(s ?? "");
        var color = new Dictionary<CheckState, string> { [CheckState.Ok] = "#5FD3A0", [CheckState.Warning] = "#F2C46B", [CheckState.Failure] = "#F06A6A", [CheckState.NotVerified] = "#8C8389" };
        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html><html lang=\"pt-BR\"><head><meta charset=\"utf-8\"><title>").Append(E(text("Health_Report_Title"))).Append("</title><style>")
          .Append("body{background:#0B0A0C;color:#F2ECEF;font-family:'Segoe UI Variable','Segoe UI',sans-serif;margin:40px;max-width:980px}")
          .Append("h1{font-weight:600;background:linear-gradient(90deg,#F2A7BE,#E0408A);-webkit-background-clip:text;color:transparent}")
          .Append(".meta{color:#A89DA4;font-size:14px}.score{font-size:48px;font-weight:600;color:#F2A7BE}")
          .Append("table{width:100%;border-collapse:collapse;margin-top:24px}td,th{padding:10px;border-bottom:1px solid #2E262B;text-align:left;vertical-align:top;font-size:14px}")
          .Append(".pill{border:1px solid;border-radius:10px;padding:2px 10px;font-size:12px;font-weight:600;white-space:nowrap}.ev{color:#A89DA4;font-size:12px}</style></head><body>");
        sb.Append("<h1>").Append(E(text("Health_Report_Title"))).Append("</h1>");
        sb.Append("<p class=\"meta\">").Append(E(c.At.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.GetCultureInfo("pt-BR")))).Append(" · Lotus Sound ").Append(E(c.AppVersion))
          .Append(" · Windows ").Append(E(c.WindowsBuild)).Append("</p>");
        sb.Append("<p class=\"score\">").Append(c.Score is { } s ? s + "/100" : E(text("Health_Score_None"))).Append("</p>");
        if (c.Drivers.Count > 0) sb.Append("<p class=\"meta\">").Append(E(string.Join(" · ", c.Drivers))).Append("</p>");
        sb.Append("<table><tr><th>").Append(E(text("Health_Report_Check"))).Append("</th><th>").Append(E(text("Health_Report_State"))).Append("</th><th>")
          .Append(E(text("Health_Report_What"))).Append("</th></tr>");
        foreach (var r in rows)
            sb.Append("<tr><td>").Append(E(r.Title)).Append("</td><td><span class=\"pill\" style=\"color:").Append(color[r.Check.Result.State]).Append("\">").Append(E(r.State))
              .Append("</span></td><td>").Append(E(r.Explain)).Append(r.Action.Length > 0 ? "<br><b>" + E(r.Action) + "</b>" : "")
              .Append(r.Check.Evidence.Length > 0 ? "<div class=\"ev\">" + E(r.Check.Evidence) + "</div>" : "").Append("</td></tr>");
        sb.Append("</table></body></html>");
        return sb.ToString();
    }
}
