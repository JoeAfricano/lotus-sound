using System.Security.Cryptography;
using System.Text.Json;

namespace LotusSound.Core.Elevation;

/// <summary>A request to the elevated helper, read from a temporary JSON file whose path and SHA-256 are checked.</summary>
public sealed record ElevatedRequest(string Command, IReadOnlyList<string> Arguments);

public enum ElevatedRejection { None, FileOutsideAllowedFolder, HashMismatch, InvalidJson, UnknownCommand, MissingArgument }

public sealed record ElevatedValidation(ElevatedRequest? Request, ElevatedRejection Rejection)
{
    public bool Accepted => Rejection == ElevatedRejection.None;
}

/// <summary>The closed list of commands of ADR-005. Anything else is rejected (and logged by the helper).</summary>
public static class ElevatedCommands
{
    public const string RestartAudioDevice = "restart-audio-device";
    public const string BackupRegistry = "backup-registry";
    public const string ApplyRegistryDiff = "apply-registry-diff";
    public const string WriteApoConfig = "write-apo-config";
    public const string EngineInstall = "engine-install";
    public const string EngineRemove = "engine-remove";
    public static readonly IReadOnlySet<string> Allowed = new HashSet<string>(StringComparer.Ordinal)
        { RestartAudioDevice, BackupRegistry, ApplyRegistryDiff, WriteApoConfig, EngineInstall, EngineRemove };

    public static ElevatedValidation Validate(string requestPath, string expectedSha256, string allowedFolder, byte[] content)
    {
        var full = Path.GetFullPath(requestPath);
        var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(allowedFolder)) + Path.DirectorySeparatorChar;
        if (!full.StartsWith(folder, StringComparison.OrdinalIgnoreCase)) return new(null, ElevatedRejection.FileOutsideAllowedFolder);
        var actual = Convert.ToHexString(SHA256.HashData(content));
        if (!string.Equals(actual, expectedSha256, StringComparison.OrdinalIgnoreCase)) return new(null, ElevatedRejection.HashMismatch);
        ElevatedRequest? request;
        try { request = JsonSerializer.Deserialize<ElevatedRequest>(content, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }); }
        catch (JsonException) { return new(null, ElevatedRejection.InvalidJson); }
        if (request is null || request.Command is null) return new(null, ElevatedRejection.InvalidJson);
        if (!Allowed.Contains(request.Command)) return new(request, ElevatedRejection.UnknownCommand);
        if (request.Arguments is null || request.Arguments.Count == 0 || request.Arguments.Any(string.IsNullOrWhiteSpace))
            return new(request, ElevatedRejection.MissingArgument);
        return new(request, ElevatedRejection.None);
    }
}
