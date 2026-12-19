using System.Runtime.InteropServices;
using LotusSound.Core.QuickSwitch;

namespace LotusSound.Infrastructure.Audio;

/// <summary>The Windows "information" sound, which plays on the default device: so it is heard on the output just chosen.</summary>
public sealed partial class ConfirmationBeep : IConfirmationSound
{
    private const uint MbIconInformation = 0x40;

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool MessageBeep(uint type);

    public void Play() => MessageBeep(MbIconInformation);
}
