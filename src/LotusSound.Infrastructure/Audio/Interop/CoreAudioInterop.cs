using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace LotusSound.Infrastructure.Audio.Interop;

// Own source-generated COM interop for the documented Core Audio APIs (mmdeviceapi.h, devicetopology.h,
// functiondiscoverykeys_devpkey.h). Vtable order follows the Windows SDK headers exactly. No third-party code.

[StructLayout(LayoutKind.Sequential)]
internal struct PropertyKey(Guid fmtid, uint pid) { public Guid FormatId = fmtid; public uint PropertyId = pid; }

[StructLayout(LayoutKind.Sequential)]
internal struct PropVariant { public ushort Type; public ushort R1, R2, R3; public nint Value; public nint Value2; }

[StructLayout(LayoutKind.Sequential)]
internal struct KsJackDescription
{
    public uint ChannelMapping; public uint Color; public int ConnectionType; public int GeoLocation; public int GenLocation;
    public int PortConnection; public int IsConnected;
}

[StructLayout(LayoutKind.Sequential)]
internal struct KsJackDescription2 { public uint DeviceStateInfo; public uint JackCapabilities; }

[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16), Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
internal partial interface IMMDeviceEnumerator
{
    void EnumAudioEndpoints(int dataFlow, uint stateMask, out IMMDeviceCollection devices);
    void GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    void GetDevice(string id, out IMMDevice device);
    void RegisterEndpointNotificationCallback(IMMNotificationClient client);
    void UnregisterEndpointNotificationCallback(IMMNotificationClient client);
}

[GeneratedComInterface, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E")]
internal partial interface IMMDeviceCollection
{
    void GetCount(out uint count);
    void Item(uint index, out IMMDevice device);
}

[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16), Guid("D666063F-1587-4E43-81F1-B948E807363F")]
internal partial interface IMMDevice
{
    void Activate(in Guid iid, uint clsCtx, nint activationParams, out nint instance);
    void OpenPropertyStore(uint access, out IPropertyStore store);
    void GetId(out string id);
    void GetState(out uint state);
}

[GeneratedComInterface, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
internal partial interface IPropertyStore
{
    void GetCount(out uint count);
    void GetAt(uint index, out PropertyKey key);
    void GetValue(in PropertyKey key, out PropVariant value);
    void SetValue(in PropertyKey key, in PropVariant value);
    void Commit();
}

[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16), Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0")]
internal partial interface IMMNotificationClient
{
    void OnDeviceStateChanged(string deviceId, uint newState);
    void OnDeviceAdded(string deviceId);
    void OnDeviceRemoved(string deviceId);
    void OnDefaultDeviceChanged(int flow, int role, string? defaultDeviceId);
    void OnPropertyValueChanged(string deviceId, PropertyKey key);
}

[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16), Guid("2A07407E-6497-4A18-9787-32F79BD0D98F")]
internal partial interface IDeviceTopology
{
    void GetConnectorCount(out uint count);
    void GetConnector(uint index, out IConnector connector);
    void GetSubunitCount(out uint count);
    void GetSubunit(uint index, out nint subunit);
    void GetPartById(uint id, out IPart part);
    void GetDeviceId(out string deviceId);
}

[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16), Guid("9C2C4058-23F5-41DE-877A-DF3AF236A09E")]
internal partial interface IConnector
{
    void GetType(out int type);
    void GetDataFlow(out int flow);
    void ConnectTo(IConnector other);
    void Disconnect();
    void IsConnected(out int connected);
    void GetConnectedTo(out IConnector other);
    void GetConnectorIdConnectedTo(out string id);
    void GetDeviceIdConnectedTo(out string id);
}

[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16), Guid("AE2DE0E4-5BCA-4F2D-AA46-5D13F8FDB3A9")]
internal partial interface IPart
{
    void GetName(out string name);
    void GetLocalId(out uint id);
    void GetGlobalId(out string id);
    void GetPartType(out int type);
    void GetSubType(out Guid subType);
    void GetControlInterfaceCount(out uint count);
    void GetControlInterface(uint index, out nint control);
    void EnumPartsIncoming(out nint parts);
    void EnumPartsOutgoing(out nint parts);
    void GetTopologyObject(out IDeviceTopology topology);
    void Activate(uint clsCtx, in Guid iid, out nint instance);
}

[GeneratedComInterface, Guid("4509F757-2D46-4637-8E62-CE7DB944F57B")]
internal partial interface IKsJackDescription
{
    void GetJackCount(out uint count);
    void GetJackDescription(uint index, out KsJackDescription description);
}

[GeneratedComInterface, Guid("478F3A9B-E0C9-4827-9228-6F5505FFE76A")]
internal partial interface IKsJackDescription2
{
    void GetJackCount(out uint count);
    void GetJackDescription2(uint index, out KsJackDescription2 description);
}

internal static partial class Com
{
    public const uint ClsCtxAll = 0x17, ClsCtxInprocServer = 0x1;
    public static readonly Guid MMDeviceEnumeratorClsid = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    private static readonly StrategyBasedComWrappers Wrappers = new();

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid clsid, nint outer, uint context, in Guid iid, out nint instance);

    [LibraryImport("ole32.dll")]
    public static partial int PropVariantClear(ref PropVariant value);

    public static T Create<T>(Guid clsid) where T : class
    {
        var hr = CoCreateInstance(clsid, 0, ClsCtxAll, typeof(T).GUID, out var ptr);
        Marshal.ThrowExceptionForHR(hr);
        return Wrap<T>(ptr);
    }

    /// <summary>Wraps a raw interface pointer we own one reference of.</summary>
    public static T Wrap<T>(nint ptr) where T : class
    {
        try { return (T)Wrappers.GetOrCreateObjectForComInstance(ptr, CreateObjectFlags.UniqueInstance); }
        finally { Marshal.Release(ptr); }
    }

    public static T? Query<T>(object instance) where T : class => instance as T;

    /// <summary>Releases the native object now instead of waiting for the garbage collector.</summary>
    public static void Release(object? instance) { if (instance is ComObject com) com.FinalRelease(); }

    public static nint ToPointer<T>(T instance) where T : class =>
        Wrappers.GetOrCreateComInterfaceForObject(instance, CreateComInterfaceFlags.None);
}
