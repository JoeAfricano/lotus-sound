using LotusSound.Core.Audio;
using LotusSound.Core.Domain;

namespace LotusSound.Core.Connections;

/// <summary>What the user says is plugged into a jack (drag Caixa / Fone / Headset / Nada).</summary>
public enum DeviceRole { Speakers, Headphones, Headset, Nothing }

public enum ConnectionCase
{
    /// <summary>Speakers and headphones not both declared yet.</summary>
    Incomplete,
    /// <summary>Case A: separate Windows devices; switching is just the Windows default.</summary>
    SeparateDevices,
    /// <summary>Case B: same Windows device; the driver decides (reference PC).</summary>
    SameDevice,
    /// <summary>Case C: the driver does not report jacks; everything follows the user's answers, not verified.</summary>
    NoDetection,
}

/// <summary>A jack of the case, identified by its content (adapter, place, color, order), never by a registry index.</summary>
public sealed record PhysicalJack(string Key, string ColorHex, bool HasColor, JackLocation Location, PlugState Plug, bool HasPresenceDetection,
    string? EndpointId, string? EndpointName, string? AdapterDeviceId, bool IsVirtual, bool IsInputNow = false)
{
    public bool IsRealtek => AdapterDeviceId?.Contains("ven_10ec", StringComparison.OrdinalIgnoreCase) == true;
}

public sealed record JackStatus(string Key, DeviceRole? Role, CheckResult Check);

public sealed record ConnectionPlan(ConnectionCase Case, IReadOnlyList<JackStatus> Jacks, PhysicalJack? Speakers, PhysicalJack? Phones)
{
    public bool IsRealtekSameDevice => Case == ConnectionCase.SameDevice && Speakers?.IsRealtek == true;
}

/// <summary>Saved answers of the assistant (SQLite port_declarations / port_layout).</summary>
public interface IPortDeclarationStore
{
    IReadOnlyDictionary<string, DeviceRole> Load();
    void Save(string jackKey, DeviceRole? role);
    string? LoadLayout();
    void SaveLayout(string? layout);
}

/// <summary>Panels the user can pick when the driver reports no jacks (Case C).</summary>
public static class PanelLayouts
{
    public const string Three = "three", Six = "six", SixOptical = "six-optical";
    public static readonly IReadOnlyList<string> All = [Three, Six, SixOptical];

    public static IReadOnlyList<PhysicalJack> Slots(string layout)
    {
        string[] colors = layout switch
        {
            Six => ["#0000FF", "#00FF00", "#FF00FF", "#FFA500", "#000001", "#808080"],
            SixOptical => ["#0000FF", "#00FF00", "#FF00FF", "#FFA500", "#000001", "#808080", "#C0C0C0"],
            _ => ["#0000FF", "#00FF00", "#FF00FF"],
        };
        return colors.Select((c, i) => new PhysicalJack($"layout:{layout}:{i}", c, true, JackLocation.Rear, PlugState.Unknown, false,
            null, null, null, IsVirtual: true)).ToList();
    }
}
