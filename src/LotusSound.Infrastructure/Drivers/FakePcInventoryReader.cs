using LotusSound.Core.Drivers;

namespace LotusSound.Infrastructure.Drivers;

/// <summary>Screen tests only (with LOTUSSOUND_FAKE_AUDIO): the reference PC as read on 19/12/2026, so prints never depend on the machine.</summary>
public sealed class FakePcInventoryReader : IPcInventoryReader
{
    public PcInventory Read() => new("Gigabyte Technology Co., Ltd.", "A520M K V2", "FC", "AuthenticAMD", "Windows 11 26H2 (build 26300)",
        [new("NVIDIA GeForce RTX 5060", "NVIDIA", "32.0.16.2147", "11-28-2026", @"pci\ven_10de&dev_2d05&subsys_53711462")],
        [
            new("NVIDIA High Definition Audio", "NVIDIA Corporation", "1.4.6.6", "8-25-2026", @"HDAUDIO\FUNC_01&VEN_10DE&DEV_00AD"),
            new("Realtek High Definition Audio", "Realtek Semiconductor Corp.", "6.0.9971.1", "3-30-2026", @"HDAUDIO\FUNC_01&VEN_10EC&DEV_0897&SUBSYS_1458A194"),
        ],
        RealtekConsoleInstalled: true);
}
