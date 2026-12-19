using System.Text.Json;
using LotusSound.Core.Audio;
using LotusSound.Infrastructure.Audio;

namespace LotusSound.HardwareTests;

public class AudioReadTests
{
    // Read-only: enumerates playback endpoints and jacks of this PC and saves what Windows reported
    // (artifacts\hardware\audio-snapshot.json) so it can become a unit-test fixture.
    [HardwareFact]
    public async Task Reads_playback_endpoints_and_jacks_of_this_PC()
    {
        var raw = await new CoreAudioReader().ReadAsync(CancellationToken.None);
        Assert.NotEmpty(raw.Endpoints);
        var root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "LotusSound.slnx"))) root = Path.GetDirectoryName(root)!;
        var folder = Path.Combine(root, "artifacts", "hardware"); Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "audio-snapshot.json"), JsonSerializer.Serialize(raw, new JsonSerializerOptions { WriteIndented = true }));
        var snapshot = AudioInterpreter.Interpret(raw, DateTimeOffset.Now);
        Assert.Equal(raw.Endpoints.Count, snapshot.Endpoints.Count);
    }

    [HardwareFact]
    public void Change_notifications_register_and_unregister()
    {
        using var source = new CoreAudioChangeSource();
        source.Start();
        source.Stop();
    }
}
