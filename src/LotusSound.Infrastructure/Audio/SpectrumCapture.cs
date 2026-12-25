using System.Runtime.InteropServices;
using LotusSound.Core.Eq;
using LotusSound.Infrastructure.Audio.Interop;
using Serilog;

namespace LotusSound.Infrastructure.Audio;

/// <summary>
/// WASAPI loopback of the default playback device (documented, read-only, shared mode): the audio is mixed to mono, analysed
/// in memory and dropped. Runs on its own MTA thread only while someone awaits <see cref="RunAsync"/>.
/// </summary>
public sealed class SpectrumCapture : ISpectrumSource
{
    private const int Render = 0, RoleMultimedia = 1, Shared = 0;
    private const uint Loopback = 0x00020000, SilentFlag = 0x2;
    private static readonly Guid FloatSubformat = new("00000003-0000-0010-8000-00AA00389B71");

    public Task<bool> RunAsync(Action<float[]> frame, CancellationToken cancellation)
    {
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { done.TrySetResult(Loop(frame, cancellation)); }
            catch (Exception ex) { Log.Warning(ex, "Spectrum capture stopped"); done.TrySetResult(false); }
        }) { IsBackground = true, Name = "LotusSound spectrum" };
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
        return done.Task;
    }

    private static bool Loop(Action<float[]> frame, CancellationToken cancellation)
    {
        var enumerator = Com.Create<IMMDeviceEnumerator>(Com.MMDeviceEnumeratorClsid);
        IMMDevice? device = null; IAudioClient? client = null; IAudioCaptureClient? capture = null;
        nint format = 0;
        try
        {
            enumerator.GetDefaultAudioEndpoint(Render, RoleMultimedia, out device);
            device.Activate(typeof(IAudioClient).GUID, Com.ClsCtxAll, 0, out var ptr);
            client = Com.Wrap<IAudioClient>(ptr);
            client.GetMixFormat(out format);
            var channels = (ushort)Marshal.ReadInt16(format, 2);
            var rate = Marshal.ReadInt32(format, 4);
            var bits = (ushort)Marshal.ReadInt16(format, 14);
            var tag = (ushort)Marshal.ReadInt16(format, 0);
            var isFloat = bits == 32 && (tag == 3 || (tag == 0xFFFE && Marshal.PtrToStructure<Guid>(format + 24) == FloatSubformat));
            if (!isFloat || channels == 0) { Log.Information("Spectrum: mix format not float32 (tag {Tag}, {Bits} bits)", tag, bits); return false; }

            client.Initialize(Shared, Loopback, 200_000 /* 20 ms */, 0, format, 0);
            client.GetService(typeof(IAudioCaptureClient).GUID, out var cap);
            capture = Com.Wrap<IAudioCaptureClient>(cap);
            var analyzer = new SpectrumAnalyzer(rate);
            var mono = new float[4800];
            client.Start();
            while (!cancellation.IsCancellationRequested)
            {
                Thread.Sleep(33);
                capture.GetNextPacketSize(out var next);
                while (next > 0)
                {
                    capture.GetBuffer(out var data, out var frames, out var flags, out _, out _);
                    var count = (int)Math.Min(frames, (uint)mono.Length);
                    if ((flags & SilentFlag) != 0) Array.Clear(mono, 0, count);
                    else unsafe
                    {
                        var samples = (float*)data;
                        for (var i = 0; i < count; i++)
                        {
                            float sum = 0;
                            for (var c = 0; c < channels; c++) sum += samples[i * channels + c];
                            mono[i] = sum / channels;
                        }
                    }
                    analyzer.Push(mono.AsSpan(0, count));
                    capture.ReleaseBuffer(frames);
                    capture.GetNextPacketSize(out next);
                }
                frame(analyzer.Compute());
            }
            client.Stop();
            return true;
        }
        finally
        {
            if (format != 0) Marshal.FreeCoTaskMem(format);
            Com.Release(capture); Com.Release(client); Com.Release(device); Com.Release(enumerator);
        }
    }
}

/// <summary>Screen tests: a fixed, gentle shape so the print shows the spectrum without reading real audio.</summary>
public sealed class FakeSpectrum : ISpectrumSource
{
    public async Task<bool> RunAsync(Action<float[]> frame, CancellationToken cancellation)
    {
        var levels = Enumerable.Range(0, SpectrumAnalyzer.Bands).Select(b => (float)(0.65 - 0.35 * b / SpectrumAnalyzer.Bands + 0.08 * Math.Sin(b * 0.9))).ToArray();
        try { while (!cancellation.IsCancellationRequested) { frame(levels); await Task.Delay(100, cancellation); } }
        catch (OperationCanceledException) { }
        return true;
    }
}
