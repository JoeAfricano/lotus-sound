using LotusSound.Core.Audio;
using LotusSound.Core.Domain;

namespace LotusSound.Core.Connections;

public static class ConnectionClassifier
{
    /// <summary>Analog jacks on the case (rear/front) with a key that survives reboots and driver reinstalls.</summary>
    public static IReadOnlyList<PhysicalJack> PhysicalJacks(AudioSnapshot snapshot)
    {
        var list = new List<PhysicalJack>();
        var seen = new Dictionary<string, int>();
        foreach (var endpoint in snapshot.Endpoints.OrderBy(e => e.Id, StringComparer.Ordinal))
            foreach (var jack in endpoint.Jacks)
            {
                if (jack.Location is not (JackLocation.Rear or JackLocation.Front)) continue;
                if (jack.Connector is JackConnector.OtherDigital or JackConnector.Internal) continue;
                var stem = $"{AdapterKey(endpoint.AdapterDeviceId)}|{jack.Location}|{jack.ColorHex}";
                var ordinal = seen[stem] = seen.GetValueOrDefault(stem, -1) + 1;
                list.Add(new PhysicalJack($"{stem}|{ordinal}", jack.ColorHex, jack.HasColor, jack.Location, jack.Plug, jack.HasPresenceDetection,
                    endpoint.Id, endpoint.Name, endpoint.AdapterDeviceId, IsVirtual: false));
            }
        // A rear jack the driver uses as an input right now (e.g. blue as line in) is still a jack the user can plug speakers into,
        // and the switch can turn it into an output. It shows up on a recording endpoint, so it is listed from there.
        var outputs = list.Select(j => j.Key[..j.Key.LastIndexOf('|')]).ToHashSet();
        var inputSeen = new Dictionary<string, int>();
        foreach (var endpoint in snapshot.Inputs.OrderBy(e => e.Id, StringComparer.Ordinal))
            foreach (var jack in endpoint.Jacks)
            {
                if (jack.Location != JackLocation.Rear || !jack.HasColor) continue;
                if (jack.Connector is JackConnector.OtherDigital or JackConnector.Internal) continue;
                var stem = $"{AdapterKey(endpoint.AdapterDeviceId)}|{jack.Location}|{jack.ColorHex}";
                if (outputs.Contains(stem)) continue;
                var ordinal = inputSeen[stem] = inputSeen.GetValueOrDefault(stem, -1) + 1;
                list.Add(new PhysicalJack($"{stem}|{ordinal}", jack.ColorHex, jack.HasColor, jack.Location, jack.Plug, jack.HasPresenceDetection,
                    endpoint.Id, endpoint.Name, endpoint.AdapterDeviceId, IsVirtual: false, IsInputNow: true));
            }
        return list.OrderBy(j => j.Location).ToList(); // rear first
    }

    /// <summary>"{2}.\\?\hdaudio#func_01&amp;ven_10ec&amp;…#{interface}\topo" → "hdaudio#func_01&amp;ven_10ec&amp;…" (hardware + instance, no filter name).</summary>
    public static string AdapterKey(string? adapterDeviceId)
    {
        if (string.IsNullOrWhiteSpace(adapterDeviceId)) return "unknown";
        var id = adapterDeviceId.ToLowerInvariant();
        var start = id.IndexOf(@"\\?\", StringComparison.Ordinal);
        if (start >= 0) id = id[(start + 4)..];
        var iface = id.IndexOf("#{", StringComparison.Ordinal);
        return iface > 0 ? id[..iface] : id;
    }

    public static ConnectionPlan Classify(IReadOnlyList<PhysicalJack> jacks, IReadOnlyDictionary<string, DeviceRole> declarations)
    {
        var statuses = jacks.Select(j => new JackStatus(j.Key, declarations.TryGetValue(j.Key, out var r) ? r : null, Check(j, declarations))).ToList();
        var speakers = jacks.FirstOrDefault(j => declarations.TryGetValue(j.Key, out var r) && r == DeviceRole.Speakers);
        var phones = jacks.FirstOrDefault(j => declarations.TryGetValue(j.Key, out var r) && r is DeviceRole.Headphones or DeviceRole.Headset);
        ConnectionCase result;
        if (jacks.Count > 0 && jacks.All(j => j.IsVirtual)) result = ConnectionCase.NoDetection;
        else if (speakers is null || phones is null) result = ConnectionCase.Incomplete;
        // One of them set as an input now, on the same sound card: the driver switches between them, like case B.
        else if (speakers.EndpointId == phones.EndpointId
                 || ((speakers.IsInputNow || phones.IsInputNow) && AdapterKey(speakers.AdapterDeviceId) == AdapterKey(phones.AdapterDeviceId)))
            result = ConnectionCase.SameDevice;
        else result = ConnectionCase.SeparateDevices;
        return new ConnectionPlan(result, statuses, speakers, phones);
    }

    // What the hardware says about the user's answer. Sensors can lie, so a mismatch is a warning, never a block.
    private static CheckResult Check(PhysicalJack jack, IReadOnlyDictionary<string, DeviceRole> declarations)
    {
        if (!declarations.TryGetValue(jack.Key, out var role)) return CheckResult.NotVerified("not-declared");
        if (jack.IsVirtual || !jack.HasPresenceDetection) return CheckResult.NotVerified("no-presence-detection");
        return (role, jack.Plug) switch
        {
            (DeviceRole.Nothing, PlugState.Plugged) => CheckResult.Warning("declared-nothing-but-plugged"),
            (DeviceRole.Nothing, _) => CheckResult.Ok("empty"),
            (_, PlugState.Plugged) => CheckResult.Ok("plugged"),
            _ => CheckResult.Warning("declared-but-empty"),
        };
    }
}
