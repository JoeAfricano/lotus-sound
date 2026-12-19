using System.Text.Json;
using LotusSound.Core.Audio;

namespace LotusSound.Infrastructure.Audio;

/// <summary>
/// Fake audio for screen tests: replays a snapshot saved from a real PC. Used only when LOTUSSOUND_FAKE_AUDIO points to
/// a JSON file (tools\Run-UiTests.ps1 sets it), so screen tests never depend on, or touch, the real audio devices.
/// </summary>
public sealed class FileAudioReader(string path) : IAudioEndpointReader, IAudioChangeSource
{
    public const string Variable = "LOTUSSOUND_FAKE_AUDIO";
    public event EventHandler? Changed { add { } remove { } }
    public void Start() { }
    public void Stop() { }
    public async Task<RawSnapshot> ReadAsync(CancellationToken cancellation) =>
        JsonSerializer.Deserialize<RawSnapshot>(await File.ReadAllTextAsync(path, cancellation)) ?? throw new InvalidDataException("Empty snapshot.");
}
