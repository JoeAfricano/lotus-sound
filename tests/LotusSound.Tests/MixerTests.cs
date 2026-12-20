using LotusSound.Core.Abstractions;
using LotusSound.Core.Localization;
using LotusSound.Core.Mixer;
using LotusSound.Core.ViewModels;

namespace LotusSound.Tests;

public class MixerTests
{
    private sealed class Settings : ISettingsStore
    {
        public readonly Dictionary<string, string> Values = [];
        public string? Get(string key) => Values.GetValueOrDefault(key);
        public void Set(string key, string value) => Values[key] = value;
    }

    private sealed class Quiet : IAppLog { public void Info(string m) { } public void Warning(string m, Exception? e = null) { } }

    private sealed class Sessions : IAudioSessionBackend
    {
        public readonly List<AudioSession> List =
        [
            new("game", 1, "cs2", @"D:\SteamLibrary\steamapps\common\Counter-Strike Global Offensive\game\bin\win64\cs2.exe", "Counter-Strike 2", false, 0.8f, false),
            new("chat", 2, "Discord", @"C:\Users\x\AppData\Local\Discord\Discord.exe", "Discord", false, 1f, false),
            new("music", 3, "Spotify", null, "Spotify", false, 0.5f, false),
            new("sys", 0, "system", null, "", true, 1f, false),
        ];
        public Task<IReadOnlyList<AudioSession>> ReadAsync(CancellationToken c) => Task.FromResult<IReadOnlyList<AudioSession>>(List.ToList());
        public Task<bool> SetVolumeAsync(string key, float v, CancellationToken c) { var i = List.FindIndex(s => s.Key == key); List[i] = List[i] with { Volume = v }; return Task.FromResult(true); }
        public Task<bool> SetMuteAsync(string key, bool m, CancellationToken c) { var i = List.FindIndex(s => s.Key == key); List[i] = List[i] with { Muted = m }; return Task.FromResult(true); }
        public Task<IReadOnlyDictionary<string, float>> PeaksAsync(CancellationToken c) => Task.FromResult<IReadOnlyDictionary<string, float>>(new Dictionary<string, float> { ["game"] = 0.4f });
        public float Volume(string key) => List.Single(s => s.Key == key).Volume;
    }

    [Fact]
    public void Programs_fall_in_the_expected_groups_and_the_users_choice_wins()
    {
        var s = new Sessions().List;
        Func<string, string?> none = _ => null;
        Assert.Equal(MixerGroup.Game, SessionGrouper.Classify(s[0], none));
        Assert.Equal(MixerGroup.Chat, SessionGrouper.Classify(s[1], none));
        Assert.Equal(MixerGroup.Media, SessionGrouper.Classify(s[2], none));
        Assert.Equal(MixerGroup.System, SessionGrouper.Classify(s[3], none));
        Assert.Equal(MixerGroup.Other, SessionGrouper.Classify(s[2] with { ProcessName = "notepad" }, none));
        Assert.Equal(MixerGroup.Chat, SessionGrouper.Classify(s[2], k => k == "mixer.group.spotify" ? "Chat" : null));
    }

    [Theory]
    [InlineData(MixerGroup.Game, 0, 1f)]
    [InlineData(MixerGroup.Chat, 0, 1f)]
    [InlineData(MixerGroup.Game, -100, 1f)]
    [InlineData(MixerGroup.Chat, -100, 0f)]
    [InlineData(MixerGroup.Game, 100, 0f)]
    [InlineData(MixerGroup.Game, 50, 0.25f)]
    [InlineData(MixerGroup.Media, 100, 1f)]
    public void ChatMix_lowers_only_the_other_side_on_a_perceptual_curve(MixerGroup group, int mix, float factor) =>
        Assert.Equal(factor, ChatMix.Factor(group, mix), 3);

    [Fact]
    public async Task ChatMix_lowers_the_game_and_the_centre_puts_every_volume_back()
    {
        var sessions = new Sessions(); var settings = new Settings();
        var vm = new MixerViewModel(sessions, settings, new TextCatalog("pt-BR"), new Quiet());
        await vm.RefreshAsync();
        Assert.Equal(["Counter-Strike 2"], vm.Groups[(int)MixerGroup.Game].Apps.Select(a => a.Name));
        Assert.Equal("Sons do sistema", vm.Groups[(int)MixerGroup.System].Apps.Single().Name);
        Assert.Equal(80, vm.Groups[(int)MixerGroup.Game].Apps.Single().Volume);

        vm.Mix = 100; // only chat
        await Task.Delay(50);
        Assert.Equal(0f, sessions.Volume("game"), 3);
        Assert.Equal(1f, sessions.Volume("chat"), 3);
        Assert.Equal(0.5f, sessions.Volume("music"), 3); // media never moves
        Assert.Equal("100% para o chat", vm.MixText);

        await vm.ResetMixAsync();
        Assert.Equal(0.8f, sessions.Volume("game"), 3);
        Assert.Equal("No centro: volumes originais", vm.MixText);
        Assert.Equal("{}", settings.Values[MixerViewModel.OriginalsKey]);
    }

    [Fact]
    public async Task Moving_a_program_to_another_group_is_remembered_and_meters_follow_the_sessions()
    {
        var sessions = new Sessions(); var settings = new Settings();
        var vm = new MixerViewModel(sessions, settings, new TextCatalog("pt-BR"), new Quiet());
        await vm.RefreshAsync();
        var spotify = vm.Groups[(int)MixerGroup.Media].Apps.Single();
        spotify.GroupIndex = (int)MixerGroup.Chat;
        Assert.Equal("Chat", settings.Values["mixer.group.spotify"]);
        Assert.Contains(spotify, vm.Groups[(int)MixerGroup.Chat].Apps);
        Assert.False(vm.Groups[(int)MixerGroup.Media].HasApps);

        await vm.UpdatePeaksAsync();
        Assert.Equal(0.4, vm.Groups[(int)MixerGroup.Game].Apps.Single().Peak, 3);

        var chat = vm.Groups[(int)MixerGroup.Chat];
        chat.Muted = true;
        await Task.Delay(50);
        Assert.All(sessions.List.Where(s => s.Key is "chat" or "music"), s => Assert.True(s.Muted));
    }
}
