using System.Runtime.InteropServices;
using LotusSound.Core.Health;

namespace LotusSound.Infrastructure.Health;

/// <summary>Plays the calibration sounds from memory on the default output (winmm PlaySound, asynchronous, documented).</summary>
public sealed partial class WinmmSoundPlayer : ISoundPlayer
{
    private const uint SndAsync = 0x0001, SndMemory = 0x0004, SndNoDefault = 0x0002, SndLoop = 0x0008;
    private GCHandle pinned;

    [LibraryImport("winmm.dll", EntryPoint = "PlaySoundW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PlaySound(nint sound, nint module, uint flags);

    public void Loop(byte[] wav) => Start(wav, SndLoop);

    public void Stop() { PlaySound(0, 0, 0); if (pinned.IsAllocated) pinned.Free(); }

    public void Play(byte[] wav) => Start(wav, 0);

    private void Start(byte[] wav, uint extra)
    {
        PlaySound(0, 0, 0); // stop the previous one before its memory is released
        if (pinned.IsAllocated) pinned.Free();
        pinned = GCHandle.Alloc(wav, GCHandleType.Pinned); // must stay alive while the sound plays asynchronously
        PlaySound(pinned.AddrOfPinnedObject(), 0, SndAsync | SndMemory | SndNoDefault | extra);
    }
}

/// <summary>Screen tests: remembers what would have played, plays nothing.</summary>
public sealed class SilentSoundPlayer : ISoundPlayer
{
    public int Played { get; private set; }
    public void Play(byte[] wav) => Played++;
}
