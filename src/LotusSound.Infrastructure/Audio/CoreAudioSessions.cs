using System.Diagnostics;
using System.Runtime.InteropServices;
using LotusSound.Core.Mixer;
using LotusSound.Infrastructure.Audio.Interop;
using Serilog;

namespace LotusSound.Infrastructure.Audio;

/// <summary>
/// Per-program volume of the current output through the documented session APIs (IAudioSessionManager2, ISimpleAudioVolume,
/// IAudioMeterInformation). Every call runs on a worker (MTA) thread; every change is read back.
/// </summary>
public sealed class CoreAudioSessions : IAudioSessionBackend
{
    private const int Render = 0, RoleMultimedia = 1, StateExpired = 2;
    private static readonly Guid Context = new("6C6E1B2A-1B57-4C4F-9C77-4C6F74757353"); // ours: Windows tags our own changes with it
    private readonly object sync = new();
    private Dictionary<string, IAudioMeterInformation> meters = [];

    public Task<IReadOnlyList<AudioSession>> ReadAsync(CancellationToken cancellation) =>
        Task.Run(() => Visit<IReadOnlyList<AudioSession>>(list =>
        {
            var result = new List<AudioSession>();
            var nextMeters = new Dictionary<string, IAudioMeterInformation>();
            foreach (var (control, key, volume, meter) in list)
            {
                control.GetState(out var state);
                if (state == StateExpired) continue;
                if (volume is null) continue; // no volume control: nothing the mixer could do with it
                volume.GetMasterVolume(out var level);
                volume.GetMute(out var muted);
                control.GetProcessId(out var pid);
                var system = control.IsSystemSoundsSession() == 0;
                var (name, path, description) = Describe(pid);
                control.GetDisplayName(out var display);
                var shown = !string.IsNullOrWhiteSpace(display) && !display.StartsWith('@') ? display : description ?? name;
                result.Add(new AudioSession(key, pid, system ? "system" : name, path, shown, system, level, muted));
                if (meter is not null) nextMeters[key] = meter;
            }
            lock (sync) meters = nextMeters;
            // Several sessions of one program (e.g. a browser) are shown as they come; nothing is merged or hidden.
            return result;
        }), cancellation).WaitAsync(TimeSpan.FromSeconds(5), cancellation);

    public Task<bool> SetVolumeAsync(string key, float volume, CancellationToken cancellation) =>
        Task.Run(() => Visit(list =>
        {
            var v = list.FirstOrDefault(s => s.Key == key).Volume;
            if (v is null) return false;
            var wanted = Math.Clamp(volume, 0f, 1f);
            v.SetMasterVolume(wanted, Context);
            v.GetMasterVolume(out var now);
            return Math.Abs(now - wanted) < 0.01f;
        }), cancellation).WaitAsync(TimeSpan.FromSeconds(5), cancellation);

    public Task<bool> SetMuteAsync(string key, bool muted, CancellationToken cancellation) =>
        Task.Run(() => Visit(list =>
        {
            var v = list.FirstOrDefault(s => s.Key == key).Volume;
            if (v is null) return false;
            v.SetMute(muted, Context);
            v.GetMute(out var now);
            return now == muted;
        }), cancellation).WaitAsync(TimeSpan.FromSeconds(5), cancellation);

    public Task<IReadOnlyDictionary<string, float>> PeaksAsync(CancellationToken cancellation) => Task.Run<IReadOnlyDictionary<string, float>>(() =>
    {
        Dictionary<string, IAudioMeterInformation> current;
        lock (sync) current = meters;
        var peaks = new Dictionary<string, float>();
        foreach (var (key, meter) in current)
        {
            try { meter.GetPeakValue(out var p); peaks[key] = p; }
            catch (COMException) { peaks[key] = 0; } // session ended since the last read
        }
        return peaks;
    }, cancellation);

    private readonly record struct Entry(IAudioSessionControl2 Control, string Key, ISimpleAudioVolume? Volume, IAudioMeterInformation? Meter);

    /// <summary>Opens the sessions of the default playback device, hands them to <paramref name="use"/>, then lets them go.</summary>
    private static T Visit<T>(Func<List<Entry>, T> use)
    {
        var enumerator = Com.Create<IMMDeviceEnumerator>(Com.MMDeviceEnumeratorClsid);
        IMMDevice? device = null;
        IAudioSessionManager2? manager = null;
        IAudioSessionEnumerator? sessions = null;
        var list = new List<Entry>();
        try
        {
            enumerator.GetDefaultAudioEndpoint(Render, RoleMultimedia, out device);
            device.Activate(typeof(IAudioSessionManager2).GUID, Com.ClsCtxAll, 0, out var ptr);
            manager = Com.Wrap<IAudioSessionManager2>(ptr);
            manager.GetSessionEnumerator(out sessions);
            sessions.GetCount(out var count);
            for (var i = 0; i < count; i++)
            {
                try
                {
                    sessions.GetSession(i, out var raw);
                    try
                    {
                        var control = QueryWrap<IAudioSessionControl2>(raw)!;
                        control.GetSessionInstanceIdentifier(out var id);
                        list.Add(new Entry(control, id, QueryWrap<ISimpleAudioVolume>(raw), QueryWrap<IAudioMeterInformation>(raw)));
                    }
                    finally { Marshal.Release(raw); }
                }
                catch (Exception ex) { Log.Debug(ex, "Audio session {Index} skipped", i); }
            }
            return use(list);
        }
        finally
        {
            Com.Release(sessions); Com.Release(manager); Com.Release(device); Com.Release(enumerator);
        }
    }

    /// <summary>QueryInterface on a raw pointer we do not own; logs the HRESULT so a refusal is visible.</summary>
    private static T? QueryWrap<T>(nint raw) where T : class
    {
        var iid = typeof(T).GUID;
        var hr = Marshal.QueryInterface(raw, in iid, out var ptr);
        if (hr != 0) { Log.Debug("QueryInterface {Type} -> 0x{Hr:X8}", typeof(T).Name, hr); return null; }
        return Com.Wrap<T>(ptr);
    }

    private static (string Name, string? Path, string? Description) Describe(uint pid)
    {
        try
        {
            using var p = Process.GetProcessById((int)pid);
            string? path = null, description = null;
            try { path = p.MainModule?.FileName; description = p.MainModule?.FileVersionInfo.FileDescription; }
            catch (Exception) { /* protected or 32/64-bit mismatch: the name is enough */ }
            return (p.ProcessName, path, string.IsNullOrWhiteSpace(description) ? null : description);
        }
        catch (Exception) { return ($"pid-{pid}", null, null); }
    }
}

/// <summary>Screen tests: a fixed set of programs (no real session is touched).</summary>
public sealed class FakeAudioSessions : IAudioSessionBackend
{
    private readonly List<AudioSession> sessions =
    [
        new("game", 101, "cs2", @"C:\Steam\steamapps\common\Counter-Strike Global Offensive\game\bin\win64\cs2.exe", "Counter-Strike 2", false, 0.8f, false),
        new("discord", 102, "Discord", @"C:\Users\x\AppData\Local\Discord\app-1.0\Discord.exe", "Discord", false, 1f, false),
        new("spotify", 103, "Spotify", @"C:\Users\x\AppData\Roaming\Spotify\Spotify.exe", "Spotify", false, 0.5f, false),
        new("system", 0, "system", null, "", true, 1f, false),
    ];

    public Task<IReadOnlyList<AudioSession>> ReadAsync(CancellationToken cancellation) => Task.FromResult<IReadOnlyList<AudioSession>>(sessions.ToList());

    public Task<bool> SetVolumeAsync(string key, float volume, CancellationToken cancellation) => Change(key, s => s with { Volume = volume });

    public Task<bool> SetMuteAsync(string key, bool muted, CancellationToken cancellation) => Change(key, s => s with { Muted = muted });

    public Task<IReadOnlyDictionary<string, float>> PeaksAsync(CancellationToken cancellation) =>
        Task.FromResult<IReadOnlyDictionary<string, float>>(sessions.ToDictionary(s => s.Key, s => s.Muted ? 0f : s.Volume * 0.6f));

    private Task<bool> Change(string key, Func<AudioSession, AudioSession> change)
    {
        var i = sessions.FindIndex(s => s.Key == key);
        if (i < 0) return Task.FromResult(false);
        sessions[i] = change(sessions[i]);
        return Task.FromResult(true);
    }
}
