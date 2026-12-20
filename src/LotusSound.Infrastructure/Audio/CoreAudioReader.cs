using System.Runtime.InteropServices;
using LotusSound.Core.Audio;
using LotusSound.Infrastructure.Audio.Interop;
using Serilog;

namespace LotusSound.Infrastructure.Audio;

/// <summary>
/// Reads playback endpoints and their jacks through Core Audio (documented APIs only, read-only). Runs on a
/// thread-pool (MTA) thread with a timeout, as the Lotus lessons ask for every audio COM call.
/// </summary>
public sealed class CoreAudioReader : IAudioEndpointReader
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> Reported = new();
    private const int Render = 0, Capture = 1, RoleConsole = 0, RoleCommunications = 2;
    private const uint StateActiveDisabledUnplugged = 0x1 | 0x2 | 0x8;
    private static readonly PropertyKey FriendlyName = new(new("A45C254E-DF1C-4EFD-8020-67D146A850E0"), 14);
    private static readonly PropertyKey InterfaceFriendlyName = new(new("026E516E-B814-414B-83CD-856D6FEF4822"), 2);
    private static readonly PropertyKey FormFactor = new(new("1DA5D803-D492-4EDD-8C23-E0C0FFEE7F0E"), 0);
    private static readonly PropertyKey DeviceFormat = new(new("F19F064D-082C-4E27-BC73-6882A1BB8E4C"), 0); // PKEY_AudioEngine_DeviceFormat
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

    public Task<RawSnapshot> ReadAsync(CancellationToken cancellation) =>
        Task.Run(Read, cancellation).WaitAsync(Timeout, cancellation);

    private static RawSnapshot Read()
    {
        var enumerator = Com.Create<IMMDeviceEnumerator>(Com.MMDeviceEnumeratorClsid);
        try
        {
            var endpoints = ReadAll(enumerator, Render);
            List<RawEndpoint> inputs;
            try { inputs = ReadAll(enumerator, Capture); }
            catch (COMException ex) { Log.Warning(ex, "Recording endpoints could not be read"); inputs = []; }
            return new RawSnapshot(endpoints, DefaultId(enumerator, RoleConsole), DefaultId(enumerator, RoleCommunications), inputs);
        }
        finally { Com.Release(enumerator); }
    }

    private static List<RawEndpoint> ReadAll(IMMDeviceEnumerator enumerator, int flow)
    {
        enumerator.EnumAudioEndpoints(flow, StateActiveDisabledUnplugged, out var collection);
        collection.GetCount(out var count);
        var endpoints = new List<RawEndpoint>((int)count);
        for (uint i = 0; i < count; i++)
        {
            collection.Item(i, out var device);
            try { endpoints.Add(ReadEndpoint(device)); }
            catch (Exception ex) { Log.Warning(ex, "Audio endpoint {Index} (flow {Flow}) could not be read", i, flow); }
            finally { Com.Release(device); }
        }
        Com.Release(collection);
        return endpoints;
    }

    private static string? DefaultId(IMMDeviceEnumerator enumerator, int role)
    {
        try
        {
            enumerator.GetDefaultAudioEndpoint(Render, role, out var device);
            device.GetId(out var id); Com.Release(device); return id;
        }
        catch (COMException) { return null; } // no default playback device
    }

    private static RawEndpoint ReadEndpoint(IMMDevice device)
    {
        device.GetId(out var id);
        device.GetState(out var state);
        string name = "", adapter = "";
        uint? formFactor = null, sampleRate = null;
        device.OpenPropertyStore(0, out var store);
        try
        {
            name = ReadString(store, FriendlyName) ?? "";
            adapter = ReadString(store, InterfaceFriendlyName) ?? "";
            formFactor = ReadUInt(store, FormFactor);
            sampleRate = ReadSampleRate(store);
        }
        finally { Com.Release(store); }

        string? adapterId = null, jacksError = null;
        List<RawJack>? jacks = null;
        try { (jacks, adapterId) = ReadJacks(device); }
        catch (Exception ex) when (ex is COMException or InvalidCastException or NullReferenceException)
        {
            jacksError = $"0x{ex.HResult:X8}";
            if (Reported.TryAdd(id + jacksError, 0)) Log.Information("Jack description unavailable for {Endpoint}: {Error}", name, jacksError); // once per endpoint and error
        }
        return new RawEndpoint(id, name, adapter, adapterId, state, formFactor, jacks, jacksError, sampleRate);
    }

    // Endpoint → its connector → the adapter's connector (an IPart) → IKsJackDescription(2). Same walk as the Windows SDK sample.
    private static (List<RawJack>? Jacks, string? AdapterId) ReadJacks(IMMDevice device)
    {
        device.Activate(typeof(IDeviceTopology).GUID, Com.ClsCtxAll, 0, out var topologyPtr);
        var topology = Com.Wrap<IDeviceTopology>(topologyPtr);
        IConnector? connector = null, other = null;
        try
        {
            topology.GetConnector(0, out connector);
            string? adapterId = null;
            try { connector.GetDeviceIdConnectedTo(out adapterId); } catch (COMException) { }
            connector.GetConnectedTo(out other);
            var part = other as IPart ?? throw new InvalidCastException("Connected connector is not a part.");
            part.Activate(Com.ClsCtxInprocServer, typeof(IKsJackDescription).GUID, out var jackPtr);
            var description = Com.Wrap<IKsJackDescription>(jackPtr);
            IKsJackDescription2? description2 = null;
            try { part.Activate(Com.ClsCtxInprocServer, typeof(IKsJackDescription2).GUID, out var ptr2); description2 = Com.Wrap<IKsJackDescription2>(ptr2); }
            catch (COMException) { } // older drivers: no presence-detection information
            try
            {
                description.GetJackCount(out var count);
                var jacks = new List<RawJack>((int)count);
                for (uint i = 0; i < count; i++)
                {
                    description.GetJackDescription(i, out var d);
                    uint? caps = null;
                    if (description2 is not null) { try { description2.GetJackDescription2(i, out var d2); caps = d2.JackCapabilities; } catch (COMException) { } }
                    jacks.Add(new RawJack(d.ChannelMapping, d.Color, d.ConnectionType, d.GeoLocation, d.GenLocation, d.PortConnection, d.IsConnected != 0, caps));
                }
                return (jacks, adapterId);
            }
            finally { Com.Release(description); Com.Release(description2); }
        }
        finally { Com.Release(other); Com.Release(connector); Com.Release(topology); }
    }

    private static string? ReadString(IPropertyStore store, PropertyKey key)
    {
        try
        {
            store.GetValue(key, out var value);
            try { return value.Type == 31 ? Marshal.PtrToStringUni(value.Value) : null; } // VT_LPWSTR
            finally { Com.PropVariantClear(ref value); }
        }
        catch (COMException) { return null; }
    }

    /// <summary>Shared-mode format of the device (VT_BLOB holding a WAVEFORMATEX): only the sample rate is kept.</summary>
    private static uint? ReadSampleRate(IPropertyStore store)
    {
        try
        {
            store.GetValue(DeviceFormat, out var value);
            try
            {
                var size = (uint)(value.Value & 0xFFFFFFFF);
                return value.Type == 65 && size >= 8 && value.Value2 != 0 ? (uint)Marshal.ReadInt32(value.Value2, 4) : null; // VT_BLOB, nSamplesPerSec
            }
            finally { Com.PropVariantClear(ref value); }
        }
        catch (COMException) { return null; }
    }

    private static uint? ReadUInt(IPropertyStore store, PropertyKey key)
    {
        try
        {
            store.GetValue(key, out var value);
            try { return value.Type == 19 ? (uint)(value.Value & 0xFFFFFFFF) : null; } // VT_UI4
            finally { Com.PropVariantClear(ref value); }
        }
        catch (COMException) { return null; }
    }
}
