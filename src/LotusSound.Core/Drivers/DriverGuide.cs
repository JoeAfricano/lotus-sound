using LotusSound.Core.Domain;

namespace LotusSound.Core.Drivers;

/// <summary>An installed driver as Windows records it (device class key). Read only.</summary>
public sealed record DriverEntry(string Name, string Provider, string Version, string? Date, string HardwareId);

/// <summary>What the PC is made of, read without administrator (ADR-007). Unknown values stay null: never guessed.</summary>
public sealed record PcInventory(
    string? BoardMaker, string? BoardModel, string? BiosVersion, string? CpuMaker, string? WindowsVersion,
    IReadOnlyList<DriverEntry> Video, IReadOnlyList<DriverEntry> Audio, bool RealtekConsoleInstalled);

public interface IPcInventoryReader
{
    PcInventory Read();
}

public enum DriverStepKind { WindowsUpdate, Chipset, Audio, Video, RealtekConsole }

/// <summary>An official page the user can open. Lotus Sound only opens the page; it never downloads or installs a driver.</summary>
public sealed record OfficialLink(string LabelKey, string Url);

public sealed record DriverStep(DriverStepKind Kind, CheckResult Check, DriverEntry? Found, IReadOnlyList<OfficialLink> Links);

/// <summary>
/// Guide for a freshly built PC: which drivers matter for sound and gaming, in what order, and where the official downloads are.
/// Only orientation. A step is OK only when the installed driver comes from the hardware maker; nothing here checks for updates.
/// </summary>
public static class DriverGuide
{
    public const string WindowsUpdateUri = "ms-settings:windowsupdate";

    // Official support pages, checked by hand on 19/12/2026 (they load in a browser).
    public static readonly OfficialLink Gigabyte = new("Drivers_Link_Board", "https://www.gigabyte.com/Support");
    public static readonly OfficialLink Asus = new("Drivers_Link_Board", "https://www.asus.com/support/");
    public static readonly OfficialLink Msi = new("Drivers_Link_Board", "https://www.msi.com/support");
    public static readonly OfficialLink Asrock = new("Drivers_Link_Board", "https://www.asrock.com/support/index.asp");
    public static readonly OfficialLink AmdDrivers = new("Drivers_Link_Amd", "https://www.amd.com/en/support/download/drivers.html");
    public static readonly OfficialLink IntelAssistant = new("Drivers_Link_Intel", "https://www.intel.com/content/www/us/en/support/detect.html");
    public static readonly OfficialLink NvidiaDrivers = new("Drivers_Link_Nvidia", "https://www.nvidia.com/en-us/drivers/");
    public static readonly OfficialLink WindowsUpdate = new("Drivers_Link_WindowsUpdate", WindowsUpdateUri);
    public static readonly OfficialLink MicrosoftArticle = new("Drivers_Link_MicrosoftArticle",
        "https://support.microsoft.com/pt-br/windows/hardware/drivers/update-drivers-through-device-manager-in-windows");

    public static readonly IReadOnlyList<OfficialLink> Help =
    [
        new("Drivers_Help_ClubeDoHardware", "https://www.clubedohardware.com.br/forums/"),
        new("Drivers_Help_Adrenaline", "https://forum.adrenaline.com.br/"),
        new("Drivers_Help_MicrosoftQA", "https://learn.microsoft.com/pt-br/answers/"),
    ];

    /// <summary>Support page of the motherboard maker, or null when the maker is not one we have checked.</summary>
    public static OfficialLink? BoardSupport(string? maker) => Normalize(maker) switch
    {
        var m when m.Contains("gigabyte") || m.Contains("aorus") => Gigabyte,
        var m when m.Contains("asus") => Asus,
        var m when m.Contains("micro-star") || m.Contains("msi") => Msi,
        var m when m.Contains("asrock") => Asrock,
        _ => null,
    };

    public static IReadOnlyList<DriverStep> Build(PcInventory pc)
    {
        var board = BoardSupport(pc.BoardMaker);
        return
        [
            new(DriverStepKind.WindowsUpdate, CheckResult.NotVerified("windows-update-not-read"), null, [WindowsUpdate, MicrosoftArticle]),
            Chipset(pc, board),
            Audio(pc, board),
            Video(pc),
            RealtekConsole(pc, board),
        ];
    }

    private static DriverStep Chipset(PcInventory pc, OfficialLink? board)
    {
        var cpu = Normalize(pc.CpuMaker);
        List<OfficialLink> links = [];
        if (board is not null) links.Add(board);
        if (cpu.Contains("amd")) links.Add(AmdDrivers);
        else if (cpu.Contains("intel")) links.Add(IntelAssistant);
        // The chipset package has no single device to read: shown as a step to do, never as OK.
        return new(DriverStepKind.Chipset, CheckResult.NotVerified("chipset-not-read"), null, links);
    }

    private static DriverStep Audio(PcInventory pc, OfficialLink? board)
    {
        // Onboard sound: Realtek (VEN_10EC) or another HD Audio codec that is not a graphics card's HDMI audio.
        var onboard = pc.Audio.FirstOrDefault(IsRealtek) ?? pc.Audio.FirstOrDefault(a => IsHdAudio(a) && !IsGpuAudio(a));
        List<OfficialLink> links = board is null ? [] : [board];
        if (onboard is null) return new(DriverStepKind.Audio, CheckResult.NotVerified("no-onboard-audio"), null, links);
        return new(DriverStepKind.Audio, IsMicrosoft(onboard) ? CheckResult.Warning("generic-windows-driver") : CheckResult.Ok("maker-driver"), onboard, links);
    }

    private static DriverStep Video(PcInventory pc)
    {
        var gpu = pc.Video.FirstOrDefault(v => !IsMicrosoft(v)) ?? pc.Video.FirstOrDefault();
        var links = new List<OfficialLink>();
        var name = Normalize(gpu?.Name + " " + gpu?.Provider + " " + gpu?.HardwareId);
        if (name.Contains("nvidia") || name.Contains("ven_10de")) links.Add(NvidiaDrivers);
        else if (name.Contains("amd") || name.Contains("radeon") || name.Contains("ven_1002")) links.Add(AmdDrivers);
        else if (name.Contains("intel") || name.Contains("ven_8086")) links.Add(IntelAssistant);
        else links.AddRange([NvidiaDrivers, AmdDrivers, IntelAssistant]);
        if (gpu is null) return new(DriverStepKind.Video, CheckResult.NotVerified("no-video-read"), null, links);
        return new(DriverStepKind.Video, IsMicrosoft(gpu) ? CheckResult.Warning("generic-windows-driver") : CheckResult.Ok("maker-driver"), gpu, links);
    }

    private static DriverStep RealtekConsole(PcInventory pc, OfficialLink? board)
    {
        List<OfficialLink> links = board is null ? [] : [board];
        if (!pc.Audio.Any(IsRealtek)) return new(DriverStepKind.RealtekConsole, CheckResult.NotVerified("no-realtek"), null, links);
        return new(DriverStepKind.RealtekConsole,
            pc.RealtekConsoleInstalled ? CheckResult.Ok("console-installed") : CheckResult.Warning("console-missing"), null, links);
    }

    public static bool IsRealtek(DriverEntry d) => Normalize(d.HardwareId).Contains("ven_10ec");
    private static bool IsHdAudio(DriverEntry d) => Normalize(d.HardwareId).StartsWith("hdaudio", StringComparison.Ordinal);
    private static bool IsGpuAudio(DriverEntry d) => Normalize(d.HardwareId) is var id && (id.Contains("ven_10de") || id.Contains("ven_1002") || id.Contains("ven_8086"));
    private static bool IsMicrosoft(DriverEntry d) => Normalize(d.Provider).StartsWith("microsoft", StringComparison.Ordinal);
    private static string Normalize(string? s) => (s ?? "").Trim().ToLowerInvariant();
}
