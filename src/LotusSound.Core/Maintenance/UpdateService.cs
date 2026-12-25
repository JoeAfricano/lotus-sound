using System.Security.Cryptography;
using System.Text.Json;
using LotusSound.Core.Domain;

namespace LotusSound.Core.Maintenance;

public interface IHttpFetcher
{
    Task<string> GetStringAsync(Uri uri, CancellationToken cancellation);
    Task<byte[]> GetBytesAsync(Uri uri, CancellationToken cancellation);
}

public sealed record ReleaseInfo(Version Version, string Tag, string Notes, Uri Page, Uri? Setup, Uri? Sha256);

/// <summary>
/// Updates through GitHub Releases (M11). Only the project's own repository, only github.com hosts, and the installer runs
/// only after its SHA-256 matches the published ".sha256" file. Without a repository it says so (NOT VERIFIED).
/// </summary>
public sealed class UpdateService(IHttpFetcher http, string? repository, Version current)
{
    private static readonly string[] AllowedHosts = ["github.com", "api.github.com", "objects.githubusercontent.com", "release-assets.githubusercontent.com"];

    public bool HasRepository => !string.IsNullOrWhiteSpace(repository);

    public async Task<(CheckResult Result, ReleaseInfo? Release)> CheckAsync(CancellationToken cancellation)
    {
        if (!HasRepository) return (CheckResult.NotVerified("no-repository"), null);
        string json;
        try { json = await http.GetStringAsync(new Uri($"https://api.github.com/repos/{repository}/releases/latest"), cancellation); }
        catch (Exception ex) when (ex is not OperationCanceledException) { return (CheckResult.NotVerified("offline"), null); }
        var release = Parse(json);
        if (release is null) return (CheckResult.NotVerified("unreadable"), null);
        return release.Version > current ? (CheckResult.Warning("available"), release) : (CheckResult.Ok("latest"), release);
    }

    public static ReleaseInfo? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var tag = root.GetProperty("tag_name").GetString() ?? "";
            if (!Version.TryParse(tag.TrimStart('v', 'V').Split('-')[0], out var version)) return null;
            // The installer of this version (or the only .exe), and the .sha256 published for that same file name.
            var assets = root.GetProperty("assets").EnumerateArray()
                .Select(a => (Name: a.GetProperty("name").GetString() ?? "", Url: a.GetProperty("browser_download_url").GetString() ?? "")).ToList();
            var exes = assets.Where(a => a.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)).ToList();
            var exe = exes.FirstOrDefault(a => a.Name.EndsWith("-Setup-" + tag.TrimStart('v', 'V') + ".exe", StringComparison.OrdinalIgnoreCase));
            if (exe.Name is null && exes.Count == 1) exe = exes[0];
            var shaAsset = exe.Name is null ? default : assets.FirstOrDefault(a => string.Equals(a.Name, exe.Name + ".sha256", StringComparison.OrdinalIgnoreCase));
            Uri? setup = exe.Name is null ? null : new Uri(exe.Url), sha = shaAsset.Name is null ? null : new Uri(shaAsset.Url);
            return new ReleaseInfo(version, tag, root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "", new Uri(root.GetProperty("html_url").GetString() ?? ""), setup, sha);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or UriFormatException) { return null; }
    }

    /// <summary>Downloads the installer and its .sha256; returns the path only when the hash matches. A mismatch deletes the file.</summary>
    public async Task<(CheckResult Result, string? Path)> DownloadAsync(ReleaseInfo release, string folder, CancellationToken cancellation)
    {
        if (release.Setup is null || release.Sha256 is null) return (CheckResult.NotVerified("no-installer"), null);
        if (!Allowed(release.Setup) || !Allowed(release.Sha256)) return (CheckResult.Failure("host"), null);
        var expected = (await http.GetStringAsync(release.Sha256, cancellation)).Trim().Split(' ', '\t')[0].ToUpperInvariant();
        if (expected.Length != 64) return (CheckResult.Failure("sha-file"), null);
        var bytes = await http.GetBytesAsync(release.Setup, cancellation);
        var actual = Convert.ToHexString(SHA256.HashData(bytes));
        if (actual != expected) return (CheckResult.Failure("sha-mismatch"), null);
        Directory.CreateDirectory(folder);
        var path = System.IO.Path.Combine(folder, System.IO.Path.GetFileName(release.Setup.LocalPath));
        await File.WriteAllBytesAsync(path, bytes, cancellation);
        // Read back: what is on disk is what was checked.
        return Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(path, cancellation))) == expected
            ? (CheckResult.Ok("sha-ok"), path) : (CheckResult.Failure("sha-mismatch"), null);
    }

    public static bool Allowed(Uri uri) => uri.Scheme == Uri.UriSchemeHttps && AllowedHosts.Contains(uri.Host, StringComparer.OrdinalIgnoreCase);
}
