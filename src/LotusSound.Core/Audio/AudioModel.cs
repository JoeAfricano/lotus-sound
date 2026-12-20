namespace LotusSound.Core.Audio;

public enum EndpointState { Active, Disabled, NotPresent, Unplugged, Unknown }
public enum JackLocation { Rear, Front, Other, Unknown }
public enum JackConnector { Unknown, Mini35, Quarter, Rca, Optical, OtherDigital, OtherAnalog, Din, Xlr, Combination, Internal }
/// <summary>Plugged/Empty only when the jack has presence detection; otherwise Unknown ("não verificado").</summary>
public enum PlugState { Plugged, Empty, Unknown }

/// <summary>What the driver reports for one jack (KSJACK_DESCRIPTION + KSJACK_DESCRIPTION2), untouched.</summary>
public sealed record RawJack(uint ChannelMapping, uint Color, int ConnectionType, int GeoLocation, int GenLocation, int PortConnection,
    bool IsConnected, uint? Capabilities);

/// <summary>A playback endpoint as read from Windows, before interpretation.</summary>
public sealed record RawEndpoint(string Id, string Name, string? AdapterName, string? AdapterDeviceId, uint State, uint? FormFactor,
    IReadOnlyList<RawJack>? Jacks, string? JacksError, uint? SampleRate = null);

/// <summary>Inputs: recording endpoints, read only for their jacks (a rear jack set as line in shows up there, not among the outputs).</summary>
public sealed record RawSnapshot(IReadOnlyList<RawEndpoint> Endpoints, string? DefaultId, string? DefaultCommunicationsId, IReadOnlyList<RawEndpoint>? Inputs = null);

public sealed record JackInfo(string ColorHex, bool HasColor, JackLocation Location, JackConnector Connector, int Channels,
    PlugState Plug, bool HasPresenceDetection);

public sealed record AudioEndpoint(string Id, string Name, string? AdapterName, string? AdapterDeviceId, EndpointState State,
    bool IsDefault, bool IsDefaultCommunications, IReadOnlyList<JackInfo> Jacks, bool JacksAvailable)
{
    public bool IsRealtek => AdapterDeviceId?.Contains("VEN_10EC", StringComparison.OrdinalIgnoreCase) == true;
}

public sealed record AudioSnapshot(DateTimeOffset TakenAt, IReadOnlyList<AudioEndpoint> Endpoints, IReadOnlyList<string> Anomalies)
{
    /// <summary>Recording endpoints, for their jacks only (never a target of any switch).</summary>
    public IReadOnlyList<AudioEndpoint> Inputs { get; init; } = [];

    public AudioEndpoint? Default => Endpoints.FirstOrDefault(e => e.IsDefault);
}

/// <summary>Reads the audio of the PC. Read-only. Implemented with Core Audio in Infrastructure, faked in tests.</summary>
public interface IAudioEndpointReader
{
    Task<RawSnapshot> ReadAsync(CancellationToken cancellation);
}

/// <summary>Tells when something changed (device added/removed, plugged, default changed). Event driven, no polling.</summary>
public interface IAudioChangeSource
{
    event EventHandler? Changed;
    void Start();
    void Stop();
}
