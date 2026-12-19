using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using LotusSound.Core.QuickSwitch;
using LotusSound.Infrastructure.Audio.Interop;
using Serilog;

namespace LotusSound.Infrastructure.Audio;

/// <summary>
/// The ONLY place that calls IPolicyConfig (undocumented, ADR-002) to set the default playback device. The caller reads the
/// default back with the documented IMMDeviceEnumerator before calling a switch done.
/// </summary>
public sealed partial class PolicyConfigDefaultSetter : IDefaultOutputSetter
{
    private static readonly Guid PolicyConfigClientClsid = new("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9");
    private const int RoleConsole = 0, RoleMultimedia = 1;
    private static readonly Lazy<bool> Available = new(Probe);

    public bool IsAvailable => Available.Value;

    public Task<bool> SetDefaultAsync(string endpointId, CancellationToken cancellation) =>
        Task.Run(() => Set(endpointId), cancellation).WaitAsync(CoreAudioReader.Timeout, cancellation);

    private static bool Set(string endpointId)
    {
        IPolicyConfig? policy = null;
        try
        {
            policy = Com.Create<IPolicyConfig>(PolicyConfigClientClsid);
            // "Dispositivo padrão" in Windows = console + multimedia. The communications device is left as the user set it.
            return policy.SetDefaultEndpoint(endpointId, RoleConsole) >= 0 && policy.SetDefaultEndpoint(endpointId, RoleMultimedia) >= 0;
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            Log.Warning(ex, "IPolicyConfig.SetDefaultEndpoint failed (0x{HResult:X8})", ex.HResult);
            return false;
        }
        finally { Com.Release(policy); }
    }

    private static bool Probe()
    {
        try { Com.Release(Com.Create<IPolicyConfig>(PolicyConfigClientClsid)); return true; }
        catch (Exception ex) when (ex is COMException or InvalidCastException)
        {
            Log.Warning(ex, "IPolicyConfig is not available on this Windows build");
            return false;
        }
    }

    // Vtable order of IPolicyConfig (Windows 7 and later). Only SetDefaultEndpoint is used; the slots before it keep the order.
    [GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16), Guid("F8679F50-850A-41CF-9C72-430F290290C8")]
    internal partial interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat(string device, nint format);
        [PreserveSig] int GetDeviceFormat(string device, int defaultFormat, nint format);
        [PreserveSig] int ResetDeviceFormat(string device);
        [PreserveSig] int SetDeviceFormat(string device, nint endpointFormat, nint mixFormat);
        [PreserveSig] int GetProcessingPeriod(string device, int defaultPeriod, nint period, nint minPeriod);
        [PreserveSig] int SetProcessingPeriod(string device, nint period);
        [PreserveSig] int GetShareMode(string device, nint mode);
        [PreserveSig] int SetShareMode(string device, nint mode);
        [PreserveSig] int GetPropertyValue(string device, int fxStore, nint key, nint value);
        [PreserveSig] int SetPropertyValue(string device, int fxStore, nint key, nint value);
        [PreserveSig] int SetDefaultEndpoint(string device, int role);
        [PreserveSig] int SetEndpointVisibility(string device, int visible);
    }
}
