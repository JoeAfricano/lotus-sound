using System.Runtime.InteropServices.Marshalling;
using LotusSound.Core.Audio;
using LotusSound.Infrastructure.Audio.Interop;
using Serilog;

namespace LotusSound.Infrastructure.Audio;

/// <summary>
/// IMMNotificationClient: Windows calls us when a device is added/removed, plugged/unplugged or the default changes.
/// Bursts are merged (300 ms) into one Changed. Registered only while a screen (or later the tray mode) needs it.
/// </summary>
public sealed partial class CoreAudioChangeSource : IAudioChangeSource, IDisposable
{
    private readonly Lock gate = new();
    private IMMDeviceEnumerator? enumerator;
    private Client? client;
    private Timer? debounce;
    public event EventHandler? Changed;

    public void Start()
    {
        lock (gate)
        {
            if (enumerator is not null) return;
            try
            {
                enumerator = Com.Create<IMMDeviceEnumerator>(Com.MMDeviceEnumeratorClsid);
                client = new Client(this);
                enumerator.RegisterEndpointNotificationCallback(client);
                debounce = new Timer(_ => Changed?.Invoke(this, EventArgs.Empty));
            }
            catch (Exception ex) { Log.Warning(ex, "Audio change notifications unavailable"); Stop(); }
        }
    }

    public void Stop()
    {
        lock (gate)
        {
            try { if (enumerator is not null && client is not null) enumerator.UnregisterEndpointNotificationCallback(client); }
            catch (Exception ex) { Log.Warning(ex, "Unregistering audio notifications failed"); }
            Com.Release(enumerator); enumerator = null; client = null;
            debounce?.Dispose(); debounce = null;
        }
    }

    public void Dispose() => Stop();

    private void Signal() { lock (gate) debounce?.Change(300, Timeout.Infinite); }

    [GeneratedComClass]
    private sealed partial class Client(CoreAudioChangeSource owner) : IMMNotificationClient
    {
        public void OnDeviceStateChanged(string deviceId, uint newState) => owner.Signal();
        public void OnDeviceAdded(string deviceId) => owner.Signal();
        public void OnDeviceRemoved(string deviceId) => owner.Signal();
        public void OnDefaultDeviceChanged(int flow, int role, string? defaultDeviceId) { if (flow == 0) owner.Signal(); }
        public void OnPropertyValueChanged(string deviceId, PropertyKey key) { }
    }
}
