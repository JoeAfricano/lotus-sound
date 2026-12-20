namespace LotusSound.Core.Mixer;

/// <summary>A program playing sound on the current output (one Windows audio session).</summary>
public sealed record AudioSession(string Key, uint ProcessId, string ProcessName, string? ExePath, string DisplayName, bool IsSystem, float Volume, bool Muted);

public enum MixerGroup { Game, Chat, Media, System, Other }

/// <summary>Reads and changes the per-program volume of the current output (documented session APIs only).</summary>
public interface IAudioSessionBackend
{
    Task<IReadOnlyList<AudioSession>> ReadAsync(CancellationToken cancellation);

    /// <summary>Sets the volume (0..1) and reads it back: true only when Windows now reports it.</summary>
    Task<bool> SetVolumeAsync(string key, float volume, CancellationToken cancellation);

    /// <summary>Sets mute and reads it back.</summary>
    Task<bool> SetMuteAsync(string key, bool muted, CancellationToken cancellation);

    /// <summary>Peak level (0..1) of each session read by the last ReadAsync; only called while the Mixer is on screen.</summary>
    Task<IReadOnlyDictionary<string, float>> PeaksAsync(CancellationToken cancellation);
}

/// <summary>Automatic groups: the user's choice first, then system sounds, game folders and well-known programs.</summary>
public static class SessionGrouper
{
    public const string OverridePrefix = "mixer.group.";

    private static readonly string[] GameFolders =
        [@"\steamapps\common\", @"\epic games\", @"\gog galaxy\games\", @"\gog games\", @"\riot games\", @"\xboxgames\", @"\battle.net\", @"\ubisoft game launcher\games\", @"\ea games\"];
    private static readonly HashSet<string> Chat = new(StringComparer.OrdinalIgnoreCase)
        { "discord", "discordptb", "discordcanary", "teamspeak", "ts3client_win64", "ts3client_win32", "skype", "slack", "teams", "ms-teams", "zoom", "whatsapp", "telegram", "element", "mumble", "guilded" };
    private static readonly HashSet<string> Media = new(StringComparer.OrdinalIgnoreCase)
        { "spotify", "vlc", "mpc-hc64", "mpc-hc", "mpc-be64", "foobar2000", "musicbee", "aimp", "itunes", "applemusic", "chrome", "msedge", "firefox", "opera", "brave", "vivaldi", "wmplayer", "music.ui", "deezer", "tidal", "obs64" };

    public static MixerGroup Classify(AudioSession session, Func<string, string?> setting)
    {
        if (Enum.TryParse<MixerGroup>(setting(OverridePrefix + session.ProcessName.ToLowerInvariant()), out var chosen)) return chosen;
        if (session.IsSystem) return MixerGroup.System;
        var path = session.ExePath?.ToLowerInvariant() ?? "";
        if (GameFolders.Any(path.Contains)) return MixerGroup.Game;
        if (Chat.Contains(session.ProcessName)) return MixerGroup.Chat;
        if (Media.Contains(session.ProcessName)) return MixerGroup.Media;
        return MixerGroup.Other;
    }
}

/// <summary>
/// ChatMix without a driver: −100 = only the game, +100 = only the chat, 0 = everyone at the volume they had.
/// It works per program (Windows sessions), so it cannot split sounds inside one program.
/// </summary>
public static class ChatMix
{
    /// <summary>Factor (0..1) applied to the original volume of a program in this group.</summary>
    public static float Factor(MixerGroup group, int mix)
    {
        mix = Math.Clamp(mix, -100, 100);
        // Leaning to chat lowers the game, and the other way round; other groups never change.
        var lowered = group switch { MixerGroup.Game when mix > 0 => mix, MixerGroup.Chat when mix < 0 => -mix, _ => 0 };
        var x = 1f - lowered / 100f;
        return x * x; // perceptual curve: the first half of the slider already makes a clear difference, the end is silence
    }
}
