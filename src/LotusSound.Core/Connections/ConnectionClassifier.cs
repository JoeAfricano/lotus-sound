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
        else result = speakers.EndpointId == phones.EndpointId ? ConnectionCase.SameDevice : ConnectionCase.SeparateDevices;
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
