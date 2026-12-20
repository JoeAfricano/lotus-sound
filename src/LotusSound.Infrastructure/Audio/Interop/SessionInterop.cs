using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace LotusSound.Infrastructure.Audio.Interop;

// Documented audio session APIs (audiopolicy.h, audioclient.h, endpointvolume.h). Vtable order follows the SDK headers.
// IAudioSessionManager2 is declared flat: its first two slots are IAudioSessionManager's (not used here).

[GeneratedComInterface, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F")]
internal partial interface IAudioSessionManager2
{
    void GetAudioSessionControl(nint sessionGuid, uint flags, out nint control);
    void GetSimpleAudioVolume(nint sessionGuid, uint flags, out nint volume);
    void GetSessionEnumerator(out IAudioSessionEnumerator sessions);
}

[GeneratedComInterface, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8")]
internal partial interface IAudioSessionEnumerator
{
    void GetCount(out int count);
    void GetSession(int index, out nint session);
}

/// <summary>IAudioSessionControl slots first, then IAudioSessionControl2.</summary>
[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16), Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D")]
internal partial interface IAudioSessionControl2
{
    void GetState(out int state);
    void GetDisplayName(out string name);
    void SetDisplayName(string name, in Guid context);
    void GetIconPath(out string path);
    void SetIconPath(string path, in Guid context);
    void GetGroupingParam(out Guid group);
    void SetGroupingParam(in Guid group, in Guid context);
    void RegisterAudioSessionNotification(nint events);
    void UnregisterAudioSessionNotification(nint events);
    void GetSessionIdentifier(out string id);
    void GetSessionInstanceIdentifier(out string id);
    void GetProcessId(out uint processId);
    [PreserveSig] int IsSystemSoundsSession(); // S_OK = system sounds, S_FALSE = not
    void SetDuckingPreference([MarshalAs(UnmanagedType.Bool)] bool optOut);
}

[GeneratedComInterface, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8")]
internal partial interface ISimpleAudioVolume
{
    void SetMasterVolume(float level, in Guid context);
    void GetMasterVolume(out float level);
    void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, in Guid context);
    void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
}

[GeneratedComInterface, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064")]
internal partial interface IAudioMeterInformation
{
    void GetPeakValue(out float peak);
}
