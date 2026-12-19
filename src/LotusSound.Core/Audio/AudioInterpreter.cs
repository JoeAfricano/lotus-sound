using System.Globalization;

namespace LotusSound.Core.Audio;

/// <summary>
/// Turns what the driver says into what Lotus Sound shows. Sensors can lie: impossible values are ignored and listed
/// as anomalies (logged), never shown as truth. "Plugged" only counts when the jack has presence detection.
/// </summary>
public static class AudioInterpreter
{
    // Windows constants (mmdeviceapi.h / devicetopology.h).
    private const uint StateActive = 1, StateDisabled = 2, StateNotPresent = 4, StateUnplugged = 8;
    private const uint PresenceDetectCapability = 0x1;

    public static AudioSnapshot Interpret(RawSnapshot raw, DateTimeOffset takenAt)
    {
        var anomalies = new List<string>();
        AudioEndpoint Map(RawEndpoint e) => new(
            e.Id, string.IsNullOrWhiteSpace(e.Name) ? e.Id : e.Name, e.AdapterName, e.AdapterDeviceId, State(e.State, e.Id, anomalies),
            e.Id == raw.DefaultId, e.Id == raw.DefaultCommunicationsId,
            (e.Jacks ?? []).Select((j, i) => Jack(j, $"{e.Name}#{i}", anomalies)).ToList(),
            e.Jacks is not null);
        var endpoints = raw.Endpoints.Select(Map).ToList();
        return new AudioSnapshot(takenAt, endpoints, anomalies) { Inputs = (raw.Inputs ?? []).Select(Map).ToList() };
    }

    public static EndpointState State(uint state, string who, List<string> anomalies) => state switch
    {
        StateActive => EndpointState.Active,
        StateDisabled => EndpointState.Disabled,
        StateNotPresent => EndpointState.NotPresent,
        StateUnplugged => EndpointState.Unplugged,
        _ => Anomaly(anomalies, $"{who}: estado {state} impossível", EndpointState.Unknown)
    };

    public static JackInfo Jack(RawJack j, string who, List<string> anomalies)
    {
        var hasColor = j.Color <= 0xFFFFFF && j.Color != 0;
        if (j.Color > 0xFFFFFF) anomalies.Add($"{who}: cor 0x{j.Color:X} impossível");
        var location = j.GeoLocation switch
        {
            1 or 7 => JackLocation.Rear,      // eGeoLocRear, eGeoLocRearPanel
            2 => JackLocation.Front,          // eGeoLocFront
            >= 3 and <= 15 => JackLocation.Other,
            _ => Anomaly(anomalies, $"{who}: local {j.GeoLocation} impossível", JackLocation.Unknown)
        };
        var connector = j.ConnectionType switch
        {
            0 => JackConnector.Unknown, 1 => JackConnector.Mini35, 2 => JackConnector.Quarter, 3 => JackConnector.Internal,
            4 => JackConnector.Rca, 5 => JackConnector.Optical, 6 => JackConnector.OtherDigital, 7 => JackConnector.OtherAnalog,
            8 => JackConnector.Din, 9 => JackConnector.Xlr, 10 => JackConnector.OtherAnalog, 11 => JackConnector.Combination,
            _ => Anomaly(anomalies, $"{who}: tipo {j.ConnectionType} impossível", JackConnector.Unknown)
        };
        var channels = System.Numerics.BitOperations.PopCount(j.ChannelMapping);
        var detection = j.Capabilities is { } caps && (caps & PresenceDetectCapability) != 0;
        var plug = !detection ? PlugState.Unknown : j.IsConnected ? PlugState.Plugged : PlugState.Empty;
        return new JackInfo(hasColor ? "#" + j.Color.ToString("X6", CultureInfo.InvariantCulture) : "#8C8389", hasColor, location, connector,
            channels, plug, detection);
    }

    private static T Anomaly<T>(List<string> anomalies, string what, T value) { anomalies.Add(what); return value; }
}
