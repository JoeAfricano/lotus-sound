using System.Security.Cryptography;
using System.Text;
using LotusSound.Core.Elevation;

namespace LotusSound.Tests;

public class ElevatedRequestTests
{
    private static readonly string Folder = Path.Combine(Path.GetTempPath(), "LotusSound", "elevated");

    private static (byte[] Bytes, string Hash) Body(string json) { var b = Encoding.UTF8.GetBytes(json); return (b, Convert.ToHexString(SHA256.HashData(b))); }

    [Fact]
    public void An_allowed_command_with_matching_hash_is_accepted()
    {
        var (bytes, hash) = Body("""{"command":"restart-audio-device","arguments":["HDAUDIO\\FUNC_01&VEN_10EC&DEV_0897\\4&1"]}""");
        var result = ElevatedCommands.Validate(Path.Combine(Folder, "r.json"), hash, Folder, bytes);
        Assert.True(result.Accepted);
        Assert.Equal(ElevatedCommands.RestartAudioDevice, result.Request!.Command);
    }

    [Theory]
    [InlineData("""{"command":"format-disk","arguments":["C:"]}""", ElevatedRejection.UnknownCommand)]
    [InlineData("""{"command":"backup-registry","arguments":[]}""", ElevatedRejection.MissingArgument)]
    [InlineData("""not json""", ElevatedRejection.InvalidJson)]
    public void Anything_else_is_rejected(string json, ElevatedRejection expected)
    {
        var (bytes, hash) = Body(json);
        Assert.Equal(expected, ElevatedCommands.Validate(Path.Combine(Folder, "r.json"), hash, Folder, bytes).Rejection);
    }

    [Fact]
    public void A_changed_file_is_rejected_by_its_hash()
    {
        var (bytes, _) = Body("""{"command":"restart-audio-device","arguments":["x"]}""");
        var (_, otherHash) = Body("""{"command":"restart-audio-device","arguments":["y"]}""");
        Assert.Equal(ElevatedRejection.HashMismatch, ElevatedCommands.Validate(Path.Combine(Folder, "r.json"), otherHash, Folder, bytes).Rejection);
    }

    [Fact]
    public void A_file_outside_the_requests_folder_is_rejected()
    {
        var (bytes, hash) = Body("""{"command":"restart-audio-device","arguments":["x"]}""");
        Assert.Equal(ElevatedRejection.FileOutsideAllowedFolder,
            ElevatedCommands.Validate(Path.Combine(Folder, "..", "r.json"), hash, Folder, bytes).Rejection);
        Assert.Equal(ElevatedRejection.FileOutsideAllowedFolder,
            ElevatedCommands.Validate(Folder + "-evil\\r.json", hash, Folder, bytes).Rejection);
    }
}
