using System.Globalization;
using System.Text;

namespace LotusSound.Core.Eq;

/// <summary>
/// The Lotus Sound engine's settings file (src/LotusSound.Engine): one command per line, read by the engine within ~100 ms.
/// Built from the same Equalizer APO text the app already writes, so presets, A/B and undo work the same with either.
/// </summary>
public static class EngineConfig
{
    public const string Clsid = "{6F3A5C1E-6B0D-4C4B-9C2E-5A1F0E7D3B21}";
    public const string DefaultFile = "default.txt";

    /// <summary>Engine text for our APO-style text. Power off (no Include line) = "bypass 1": the sound passes untouched.</summary>
    public static string FromApoText(string apoText, bool power, EngineExtras? extras = null)
    {
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder("# Lotus Sound engine settings (written by the app)\n");
        if (!power) return sb.Append("bypass 1\n").ToString();
        var parsed = AutoEqParser.Parse(string.Join('\n', apoText.Split('\n').Where(l => !l.TrimStart().StartsWith("Device", StringComparison.OrdinalIgnoreCase))), "engine");
        var preamp = Preamp(apoText) ?? parsed.Preset?.Preamp ?? 0;
        sb.Append(string.Format(inv, "preamp {0:0.0}\n", preamp));
            foreach (var b in parsed.Preset?.Bands ?? [])
                sb.Append(string.Format(inv, "band {0} {1:0.#} {2:0.0} {3:0.00}\n", b.Kind switch
                {
                    FilterKind.LowShelf => "LS",
                    FilterKind.HighShelf => "HS",
                    FilterKind.LowPass => "LP",
                    FilterKind.HighPass => "HP",
                    _ => "PK",
                }, b.Frequency, b.Kind is FilterKind.LowPass or FilterKind.HighPass ? 0 : b.Gain, b.Q));
        if (extras is { } x)
        {
            if (x.BalanceLeftDb != 0 || x.BalanceRightDb != 0) sb.Append(string.Format(inv, "gain {0:0.0} {1:0.0}\n", x.BalanceLeftDb, x.BalanceRightDb));
            if (x.Mono) sb.Append("mono 1\n");
            if (x.Swap) sb.Append("swap 1\n");
        }
        return sb.ToString();
    }

    /// <summary>The file the engine reads for an output: its endpoint GUID, or default.txt for every output.</summary>
    public static string FileFor(string? deviceMatch) =>
        string.IsNullOrWhiteSpace(deviceMatch) || deviceMatch.Trim().Equals("all", StringComparison.OrdinalIgnoreCase)
            ? DefaultFile
            : "{" + deviceMatch.Trim().Trim('{', '}').ToUpperInvariant() + "}.txt";

    /// <summary>The Device line of our APO text ("all" when absent).</summary>
    public static string DeviceOf(string apoText) =>
        apoText.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("Device:", StringComparison.OrdinalIgnoreCase))?["Device:".Length..].Trim() ?? "all";

    private static double? Preamp(string text)
    {
        var line = text.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("Preamp:", StringComparison.OrdinalIgnoreCase));
        if (line is null) return null;
        var number = new string(line["Preamp:".Length..].Trim().TakeWhile(c => char.IsDigit(c) || c is '-' or '+' or '.' or ',').ToArray());
        return double.TryParse(number.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : null;
    }

    /// <summary>A status file the engine writes every 2 s while it processes an output.</summary>
    public sealed record Status(long Frames, double Rate, int Channels, bool SettingsFound, DateTime Utc);

    public static Status? ParseStatus(string text)
    {
        var values = text.Split('\n').Select(l => l.Trim().Split(' ', 2)).Where(p => p.Length == 2).GroupBy(p => p[0]).ToDictionary(g => g.Key, g => g.First()[1]);
        if (!values.TryGetValue("frames", out var f) || !long.TryParse(f, out var frames)) return null;
        values.TryGetValue("rate", out var r); values.TryGetValue("channels", out var c); values.TryGetValue("settings", out var s); values.TryGetValue("utc", out var u);
        return new(frames, double.TryParse(r, NumberStyles.Float, CultureInfo.InvariantCulture, out var rate) ? rate : 0, int.TryParse(c, out var ch) ? ch : 0, s == "1",
            DateTime.TryParse(u, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var t) ? t : DateTime.MinValue);
    }

    /// <summary>OK only with proof: a recent status that processed sound with our settings loaded.</summary>
    public static Domain.CheckResult Processing(Status? status, DateTime nowUtc)
    {
        if (status is null) return Domain.CheckResult.NotVerified("no-status");
        if (nowUtc - status.Utc > TimeSpan.FromSeconds(10)) return Domain.CheckResult.NotVerified("no-sound-playing");
        if (status.Frames <= 0) return Domain.CheckResult.NotVerified("no-sound-playing");
        return status.SettingsFound ? Domain.CheckResult.Ok($"{status.Rate:0} Hz, {status.Channels} ch") : Domain.CheckResult.Warning("no-settings");
    }
}

/// <summary>Engine-only controls: per-side volume (balance), mono and left/right swap.</summary>
public sealed record EngineExtras(double BalanceLeftDb = 0, double BalanceRightDb = 0, bool Mono = false, bool Swap = false);
