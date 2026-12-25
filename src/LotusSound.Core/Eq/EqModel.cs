using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LotusSound.Core.Eq;

public enum FilterKind { Peaking, LowShelf, HighShelf, LowPass, HighPass }

/// <summary>One band of the parametric equalizer (limits of prompt 7.5).</summary>
public sealed record EqBand(FilterKind Kind, double Frequency, double Gain, double Q, bool Enabled = true)
{
    public const double MinFrequency = 20, MaxFrequency = 20000, MinGain = -15, MaxGain = 15, MinQ = 0.3, MaxQ = 10;
    public bool HasGain => Kind is FilterKind.Peaking or FilterKind.LowShelf or FilterKind.HighShelf;

    public EqBand Clamped() => this with
    {
        Frequency = Math.Clamp(Frequency, MinFrequency, MaxFrequency),
        Gain = HasGain ? Math.Clamp(Gain, MinGain, MaxGain) : 0,
        Q = Math.Clamp(Q, MinQ, MaxQ),
    };
}

/// <summary>A preset. Preamp null = automatic (anti-distortion).</summary>
public sealed record EqPreset(string Id, string Name, string Description, IReadOnlyList<EqBand> Bands, double? Preamp = null)
{
    public const int MaxBands = 10;
    public double EffectivePreamp => Preamp ?? EqMath.AutoPreamp(Bands);
}

/// <summary>Frequency response from the RBJ "Audio EQ Cookbook" biquads (the same filters Equalizer APO documents).</summary>
public static class EqMath
{
    public const double SampleRate = 48000;

    /// <summary>Gain in dB of one band at a frequency.</summary>
    public static double Response(EqBand band, double frequency)
    {
        if (!band.Enabled) return 0;
        var (b0, b1, b2, a0, a1, a2) = Coefficients(band.Clamped());
        var w = 2 * Math.PI * frequency / SampleRate;
        // |H(e^jw)|^2 with z = e^jw, written with cosines to stay real.
        double c1 = Math.Cos(w), c2 = Math.Cos(2 * w);
        var num = b0 * b0 + b1 * b1 + b2 * b2 + 2 * (b0 * b1 + b1 * b2) * c1 + 2 * b0 * b2 * c2;
        var den = a0 * a0 + a1 * a1 + a2 * a2 + 2 * (a0 * a1 + a1 * a2) * c1 + 2 * a0 * a2 * c2;
        return 10 * Math.Log10(Math.Max(num, 1e-20) / Math.Max(den, 1e-20));
    }

    public static double Response(IEnumerable<EqBand> bands, double frequency) => bands.Sum(b => Response(b, frequency));

    /// <summary>Log-spaced frequencies from 20 Hz to 20 kHz, for drawing the curve.</summary>
    public static IReadOnlyList<double> Frequencies(int points = 160) =>
        Enumerable.Range(0, points).Select(i => 20 * Math.Pow(1000, i / (double)(points - 1))).ToList();

    /// <summary>Anti-distortion preamp: minus the highest point of the curve (never positive).</summary>
    public static double AutoPreamp(IReadOnlyList<EqBand> bands)
    {
        var peak = Frequencies(320).Max(f => Response(bands, f));
        return Math.Round(-Math.Max(0, peak), 1);
    }

    /// <summary>1/3-octave centre frequencies from 25 Hz to 20 kHz.</summary>
    public static IReadOnlyList<double> ThirdOctaves() => Enumerable.Range(-16, 30).Select(n => 1000 * Math.Pow(2, n / 3.0)).ToList();

    /// <summary>
    /// Approximate loudness change of the curve with pink noise (equal energy per 1/3 octave): the mean power gain in dB.
    /// Used by the A/B comparison so "with EQ" is not just "louder".
    /// </summary>
    public static double LoudnessChange(IReadOnlyList<EqBand> bands, double preamp)
    {
        var mean = ThirdOctaves().Average(f => Math.Pow(10, (Response(bands, f) + preamp) / 10));
        return 10 * Math.Log10(mean);
    }

    internal static (double, double, double, double, double, double) Coefficients(EqBand b)
    {
        var w0 = 2 * Math.PI * b.Frequency / SampleRate;
        double cos = Math.Cos(w0), sin = Math.Sin(w0), alpha = sin / (2 * b.Q), a = Math.Pow(10, b.Gain / 40);
        switch (b.Kind)
        {
            case FilterKind.Peaking:
                return (1 + alpha * a, -2 * cos, 1 - alpha * a, 1 + alpha / a, -2 * cos, 1 - alpha / a);
            case FilterKind.LowPass:
                return ((1 - cos) / 2, 1 - cos, (1 - cos) / 2, 1 + alpha, -2 * cos, 1 - alpha);
            case FilterKind.HighPass:
                return ((1 + cos) / 2, -(1 + cos), (1 + cos) / 2, 1 + alpha, -2 * cos, 1 - alpha);
            case FilterKind.LowShelf:
            {
                var s = 2 * Math.Sqrt(a) * alpha;
                return (a * ((a + 1) - (a - 1) * cos + s), 2 * a * ((a - 1) - (a + 1) * cos), a * ((a + 1) - (a - 1) * cos - s),
                    (a + 1) + (a - 1) * cos + s, -2 * ((a - 1) + (a + 1) * cos), (a + 1) + (a - 1) * cos - s);
            }
            default: // HighShelf
            {
                var s = 2 * Math.Sqrt(a) * alpha;
                return (a * ((a + 1) + (a - 1) * cos + s), -2 * a * ((a - 1) + (a + 1) * cos), a * ((a + 1) + (a - 1) * cos - s),
                    (a + 1) - (a - 1) * cos + s, 2 * ((a - 1) - (a + 1) * cos), (a + 1) - (a - 1) * cos - s);
            }
        }
    }
}

/// <summary>Built-in presets (pt-BR names come from the text catalog by id). Short descriptions, no numeric promises.</summary>
public static class EqPresets
{
    public static IReadOnlyList<EqPreset> BuiltIn(Func<string, string> text) =>
    [
        new("neutral", text("Eq_Preset_neutral"), text("Eq_Preset_neutral_Desc"), []),
        new("footsteps", text("Eq_Preset_footsteps"), text("Eq_Preset_footsteps_Desc"),
            [new(FilterKind.LowShelf, 120, -4, 0.7), new(FilterKind.Peaking, 400, -2, 1), new(FilterKind.Peaking, 2500, 3, 1.2), new(FilterKind.Peaking, 5000, 4, 1.5), new(FilterKind.HighShelf, 10000, -2, 0.7)]),
        new("cinema", text("Eq_Preset_cinema"), text("Eq_Preset_cinema_Desc"),
            [new(FilterKind.LowShelf, 80, 4, 0.7), new(FilterKind.Peaking, 2000, 1.5, 1), new(FilterKind.HighShelf, 9000, 2, 0.7)]),
        new("voice", text("Eq_Preset_voice"), text("Eq_Preset_voice_Desc"),
            [new(FilterKind.HighPass, 90, 0, 0.71), new(FilterKind.Peaking, 250, -2, 1), new(FilterKind.Peaking, 1800, 3, 1), new(FilterKind.Peaking, 3500, 2, 1.4)]),
        new("bass", text("Eq_Preset_bass"), text("Eq_Preset_bass_Desc"),
            [new(FilterKind.LowShelf, 100, 6, 0.7), new(FilterKind.Peaking, 300, -1.5, 1)]),
        new("night", text("Eq_Preset_night"), text("Eq_Preset_night_Desc"),
            [new(FilterKind.LowShelf, 100, -4, 0.7), new(FilterKind.Peaking, 2500, 2.5, 0.9), new(FilterKind.HighShelf, 8000, -3, 0.7)]),
        // For everyone, not only competitive FPS: other game styles, music, harsh headsets and small speakers. Gentle moves
        // (at most 6 dB), the automatic preamp keeps them from clipping; no preset promises a measured gain.
        new("footsteps_strong", text("Eq_Preset_footsteps_strong"), text("Eq_Preset_footsteps_strong_Desc"),
            [new(FilterKind.LowShelf, 150, -6, 0.7), new(FilterKind.Peaking, 800, -1.5, 1), new(FilterKind.Peaking, 3000, 4, 1.1), new(FilterKind.Peaking, 6000, 3, 1.5), new(FilterKind.HighShelf, 11000, -2, 0.7)]),
        new("openworld", text("Eq_Preset_openworld"), text("Eq_Preset_openworld_Desc"),
            [new(FilterKind.LowShelf, 90, 3, 0.7), new(FilterKind.Peaking, 3000, 1.5, 1), new(FilterKind.HighShelf, 10000, 2.5, 0.7)]),
        new("racing", text("Eq_Preset_racing"), text("Eq_Preset_racing_Desc"),
            [new(FilterKind.LowShelf, 80, 3, 0.7), new(FilterKind.Peaking, 250, 1.5, 1), new(FilterKind.Peaking, 3000, 1, 1), new(FilterKind.HighShelf, 9000, -1, 0.7)]),
        new("music", text("Eq_Preset_music"), text("Eq_Preset_music_Desc"),
            [new(FilterKind.LowShelf, 105, 4, 0.7), new(FilterKind.Peaking, 2500, -1, 1), new(FilterKind.HighShelf, 10000, 1.5, 0.7)]),
        new("soft_treble", text("Eq_Preset_soft_treble"), text("Eq_Preset_soft_treble_Desc"),
            [new(FilterKind.Peaking, 6500, -3, 2), new(FilterKind.HighShelf, 10000, -2.5, 0.7)]),
        new("small_speakers", text("Eq_Preset_small_speakers"), text("Eq_Preset_small_speakers_Desc"),
            [new(FilterKind.HighPass, 70, 0, 0.71), new(FilterKind.Peaking, 150, 3, 1.2), new(FilterKind.Peaking, 3000, 1.5, 1)]),
    ];
}

/// <summary>Reads the "ParametricEQ.txt" files of AutoEq (Preamp line + "Filter N: ON PK Fc … Hz Gain … dB Q …").</summary>
public static class AutoEqParser
{
    public sealed record Result(EqPreset? Preset, IReadOnlyList<string> Problems);
    public const string NoFilters = "0 filtros";

    public static Result Parse(string text, string name)
    {
        var problems = new List<string>();
        var bands = new List<EqBand>();
        double? preamp = null;
        var lineNo = 0;
        foreach (var raw in text.Split('\n'))
        {
            lineNo++;
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var words = line.Split((char[])[' ', '\t', ':'], StringSplitOptions.RemoveEmptyEntries);
            if (words[0].Equals("Preamp", StringComparison.OrdinalIgnoreCase))
            {
                if (words.Length > 1 && Number(words[1]) is { } p) preamp = p; else problems.Add($"{lineNo}: preamp");
                continue;
            }
            if (!words[0].Equals("Filter", StringComparison.OrdinalIgnoreCase)) { problems.Add($"{lineNo}: ?"); continue; }
            var on = Array.FindIndex(words, w => w.Equals("ON", StringComparison.OrdinalIgnoreCase) || w.Equals("OFF", StringComparison.OrdinalIgnoreCase));
            if (on < 0 || on + 1 >= words.Length) { problems.Add($"{lineNo}: ON/OFF"); continue; }
            if (words[on].Equals("OFF", StringComparison.OrdinalIgnoreCase)) continue;
            FilterKind? kind = words[on + 1].ToUpperInvariant() switch
            {
                "PK" or "PEQ" or "MODAL" => FilterKind.Peaking,
                "LS" or "LSC" => FilterKind.LowShelf,
                "HS" or "HSC" => FilterKind.HighShelf,
                "LP" or "LPQ" => FilterKind.LowPass,
                "HP" or "HPQ" => FilterKind.HighPass,
                _ => null,
            };
            if (kind is null) { problems.Add($"{lineNo}: {words[on + 1]}"); continue; }
            var fc = After(words, "Fc"); var gain = After(words, "Gain") ?? 0; var q = After(words, "Q") ?? 0.71;
            if (fc is null) { problems.Add($"{lineNo}: Fc"); continue; }
            var band = new EqBand(kind.Value, fc.Value, gain, q);
            if (band.Clamped() != band with { Gain = band.HasGain ? band.Gain : 0 }) problems.Add($"{lineNo}: fora dos limites (ajustado)");
            bands.Add(band.Clamped());
        }
        if (bands.Count > EqPreset.MaxBands) { problems.Add($"{bands.Count} > {EqPreset.MaxBands}"); bands = bands.Take(EqPreset.MaxBands).ToList(); }
        if (bands.Count == 0) return new(null, [.. problems, NoFilters]);
        return new(new EqPreset("autoeq-" + Guid.NewGuid().ToString("N")[..8], name, "AutoEq", bands, preamp), problems);
    }

    private static double? After(string[] words, string key)
    {
        var i = Array.FindIndex(words, w => w.Equals(key, StringComparison.OrdinalIgnoreCase));
        return i >= 0 && i + 1 < words.Length ? Number(words[i + 1]) : null;
    }

    private static double? Number(string s) =>
        double.TryParse(s.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : null;
}

/// <summary>Builds the Equalizer APO text (documented syntax only) and the single Include line.</summary>
public static class ApoConfig
{
    public const string FileName = "LotusSound.txt";
    public const string IncludeLine = "Include: LotusSound.txt";

    public static string Build(EqPreset preset, string? deviceMatch, double? preampOverride = null, bool bypass = false)
    {
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        sb.AppendLine("# Lotus Sound: arquivo gerado pelo app. Edite pelo Lotus Sound.");
        sb.AppendLine("# Preset: " + preset.Name.Replace('\n', ' '));
        sb.AppendLine("Device: " + (string.IsNullOrWhiteSpace(deviceMatch) ? "all" : Clean(deviceMatch)));
        sb.AppendLine(string.Format(inv, "Preamp: {0:0.0} dB", preampOverride ?? preset.EffectivePreamp));
        if (bypass) return sb.ToString();
        var n = 1;
        foreach (var b in preset.Bands.Where(b => b.Enabled).Select(b => b.Clamped()))
        {
            sb.AppendLine(b.Kind switch
            {
                FilterKind.Peaking => string.Format(inv, "Filter {0}: ON PK Fc {1:0.#} Hz Gain {2:0.0} dB Q {3:0.00}", n, b.Frequency, b.Gain, b.Q),
                FilterKind.LowShelf => string.Format(inv, "Filter {0}: ON LSC Fc {1:0.#} Hz Gain {2:0.0} dB Q {3:0.00}", n, b.Frequency, b.Gain, b.Q),
                FilterKind.HighShelf => string.Format(inv, "Filter {0}: ON HSC Fc {1:0.#} Hz Gain {2:0.0} dB Q {3:0.00}", n, b.Frequency, b.Gain, b.Q),
                FilterKind.LowPass => string.Format(inv, "Filter {0}: ON LPQ Fc {1:0.#} Hz Q {2:0.00}", n, b.Frequency, b.Q),
                _ => string.Format(inv, "Filter {0}: ON HPQ Fc {1:0.#} Hz Q {2:0.00}", n, b.Frequency, b.Q),
            });
            n++;
        }
        return sb.ToString();
    }

    // A device name must not break the line or add another command.
    private static string Clean(string s) => new(s.Where(c => !char.IsControl(c) && c != ';').ToArray());

    public static bool HasInclude(string configText) =>
        configText.Split('\n').Any(l => l.Trim().Equals(IncludeLine, StringComparison.OrdinalIgnoreCase));

    /// <summary>config.txt with our Include line appended once; nothing else is touched.</summary>
    public static string WithInclude(string configText)
    {
        if (HasInclude(configText)) return configText;
        var nl = configText.Contains("\r\n") ? "\r\n" : "\n";
        return configText.Length == 0 || configText.EndsWith('\n') ? configText + IncludeLine + nl : configText + nl + IncludeLine + nl;
    }

    /// <summary>config.txt without our Include line; every other line stays as it was.</summary>
    public static string WithoutInclude(string configText) =>
        string.Concat(configText.Split('\n').Where(l => !l.Trim().Equals(IncludeLine, StringComparison.OrdinalIgnoreCase)).Select((l, i) => (i == 0 ? "" : "\n") + l));

    /// <summary>Our own file is valid when it parses back to the same bands (what the APO will read).</summary>
    public static bool IsValid(string ourText) => ourText.Contains("Device:") && ourText.Contains("Preamp:") &&
        AutoEqParser.Parse(string.Join('\n', ourText.Split('\n').Where(l => !l.StartsWith("Device", StringComparison.Ordinal))), "check").Problems.All(p => p == AutoEqParser.NoFilters);
}

/// <summary>Export / import of ".lotussound-eq" files (JSON).</summary>
public static class EqFile
{
    public const string Extension = ".lotussound-eq";
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    public static string Export(EqPreset preset) => JsonSerializer.Serialize(new { format = "lotussound-eq", version = 1, preset }, Options);

    public static EqPreset? Import(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.GetProperty("format").GetString() != "lotussound-eq") return null;
            var p = doc.RootElement.GetProperty("preset").Deserialize<EqPreset>(Options);
            if (p is null || p.Bands.Count > EqPreset.MaxBands + 3) return null; // + the three quick controls
            return p with { Id = "user-" + Guid.NewGuid().ToString("N")[..8], Bands = p.Bands.Select(b => b.Clamped()).ToList() };
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException) { return null; }
    }

    public static string SaveList(IEnumerable<EqPreset> presets) => JsonSerializer.Serialize(presets, Options);

    public static List<EqPreset> LoadList(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<EqPreset>>(json, Options) ?? []; }
        catch (JsonException) { return []; }
    }
}
