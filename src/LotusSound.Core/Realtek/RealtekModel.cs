using LotusSound.Core.Audio;

namespace LotusSound.Core.Realtek;

/// <summary>The Realtek device, identified by content (instance id that also appears in the Core Audio adapter id).</summary>
public sealed record RealtekDevice(string InstanceId, string DriverVersion);

public enum OutputTarget { Speakers, Headphones }

/// <summary>One jack function of the Realtek console: the n-th list of "Redefinição de tarefas do conector" and the option shown.</summary>
public sealed record ConsoleChoice(int Index, string Option);

/// <summary>What the console shows on its jack page (only the lists that can be changed).</summary>
public sealed record ConsoleState(string PageId, IReadOnlyList<string?> Options);

public enum ConsoleProblem { None, NotInstalled, NotOpen, PageNotFound, OptionNotFound, Unresponsive }

public sealed record ConsoleRead(ConsoleState? State, ConsoleProblem Problem);

/// <summary>Which jacks Windows lists on the main output in one state (e.g. caixa = green + blue, fone = green).</summary>
public sealed record JackSignature(string EndpointId, IReadOnlyList<string> Jacks)
{
    public static JackSignature? From(AudioSnapshot snapshot, string endpointId)
    {
        var endpoint = snapshot.Endpoints.FirstOrDefault(e => e.Id == endpointId);
        if (endpoint is null || !endpoint.JacksAvailable) return null;
        return new(endpointId, endpoint.Jacks.Select(j => $"{j.Location}{j.ColorHex}").Order(StringComparer.Ordinal).ToList());
    }

    public bool SameAs(JackSignature? other) => other is not null && other.EndpointId == EndpointId && other.Jacks.SequenceEqual(Jacks);
}

/// <summary>What the user taught: the console choices of each state, and how Windows sees each state.</summary>
public sealed record LearnedRetask(RealtekDevice Device, string PageId, int ListCount, IReadOnlyList<ConsoleChoice> SpeakersChoices,
    IReadOnlyList<ConsoleChoice> HeadphonesChoices, JackSignature Speakers, JackSignature Headphones, DateTimeOffset LearnedAt)
{
    public IReadOnlyList<ConsoleChoice> ChoicesFor(OutputTarget target) => target == OutputTarget.Speakers ? SpeakersChoices : HeadphonesChoices;
    public JackSignature SignatureFor(OutputTarget target) => target == OutputTarget.Speakers ? Speakers : Headphones;

    public OutputTarget? Current(AudioSnapshot snapshot)
    {
        var now = JackSignature.From(snapshot, Speakers.EndpointId);
        return Speakers.SameAs(now) ? OutputTarget.Speakers : Headphones.SameAs(now) ? OutputTarget.Headphones : null;
    }
}

public enum ApplyOutcome { Done, Failed }

/// <summary>Finds the Realtek device behind a Core Audio adapter id (read-only).</summary>
public interface IRealtekDeviceReader
{
    RealtekDevice? Find(string? adapterDeviceId);
}

/// <summary>
/// The Realtek Audio Console, driven through UI Automation the same way a person would (ADR-003, revised in M4):
/// the console talks to the driver, so its changes are signed and applied at once, without admin and without restarting audio.
/// </summary>
public interface IRealtekConsole
{
    bool IsInstalled { get; }
    /// <summary>Opens it (teaching step 2).</summary>
    bool TryOpen();
    /// <summary>Reads the jack page that is open now (teaching).</summary>
    Task<ConsoleRead> ReadOpenPageAsync(CancellationToken cancellation);
    /// <summary>True when the console window is open now (automatic learning closes it again only if it opened it).</summary>
    bool IsOpen { get; }
    /// <summary>Opens the console if needed and reads its jack page: every list, what it shows and the options it offers. Changes nothing.</summary>
    Task<(ConsolePage? Page, ConsoleProblem Problem)> ReadJackPageAsync(CancellationToken cancellation);
    /// <summary>Closes the console window.</summary>
    void Close();
    /// <summary>Opens the console if needed, goes to the learned page, selects the options, reads them back, closes what it opened.</summary>
    Task<ConsoleProblem> ApplyAsync(string pageId, IReadOnlyList<ConsoleChoice> choices, CancellationToken cancellation);
}

public interface ILearnedRetaskStore
{
    LearnedRetask? Load();
    void Save(LearnedRetask learned);
    void Clear();
}

public static class AdapterIds
{
    /// <summary>"{2}.\\?\hdaudio#func_01&amp;ven_10ec…#5&amp;2d73551f&amp;0&amp;0001#{iface}\topo" → "HDAUDIO\FUNC_01&amp;VEN_10EC…\5&amp;2D73551F&amp;0&amp;0001".</summary>
    public static string? ToInstanceId(string? adapterDeviceId)
    {
        if (string.IsNullOrWhiteSpace(adapterDeviceId)) return null;
        var start = adapterDeviceId.IndexOf(@"\\?\", StringComparison.Ordinal);
        var s = start >= 0 ? adapterDeviceId[(start + 4)..] : adapterDeviceId;
        var end = s.IndexOf("#{", StringComparison.Ordinal);
        if (end <= 0) return null;
        var parts = s[..end].Split('#');
        return parts.Length == 3 ? string.Join('\\', parts).ToUpperInvariant() : null;
    }
}

/// <summary>At most one switch every 5 seconds (master prompt 7.2).</summary>
public sealed class SwitchRateLimit(TimeProvider clock)
{
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);
    private DateTimeOffset? last;
    public bool TryEnter()
    {
        var now = clock.GetUtcNow();
        if (last is { } l && now - l < Interval) return false;
        last = now; return true;
    }
}

/// <summary>One list of the console's jack page, with every option it offers.</summary>
public sealed record ConsoleList(int Index, string? Selected, bool Enabled, IReadOnlyList<string> Options);

public sealed record ConsolePage(string PageId, IReadOnlyList<ConsoleList> Lists);

/// <summary>
/// The two jack functions automatic learning needs, by the text the console shows (it follows the Windows language).
/// Unknown text means the console is not one we know: automatic learning stops and the manual teaching stays available.
/// </summary>
public static class ConsoleOptions
{
    public static readonly string[] Input = ["Entrada de linha", "Line In", "Line-In"];
    public static readonly string[] Output = ["Saída do alto-falante frontal", "Front Speaker Out", "Front Speaker Output"];
    /// <summary>Inputs other than line in (left alone while learning).</summary>
    public static readonly string[] OtherInputs = ["Entrada de microfone", "Mic In", "Microphone In", "Microphone"];

    public static bool IsInput(string? option) => option is not null && (Find([option], Input) ?? Find([option], OtherInputs)) is not null;

    public static string? Find(IEnumerable<string> options, IReadOnlyList<string> names) =>
        options.FirstOrDefault(o => names.Any(n => string.Equals(n, o.Trim(), StringComparison.OrdinalIgnoreCase)));
}
