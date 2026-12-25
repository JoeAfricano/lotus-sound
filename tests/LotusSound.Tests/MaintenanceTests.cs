using System.Security.Cryptography;
using LotusSound.Core.Abstractions;
using LotusSound.Core.Domain;
using LotusSound.Core.Eq;
using LotusSound.Core.Journal;
using LotusSound.Core.Maintenance;
using LotusSound.Core.ViewModels;
using LotusSound.Infrastructure.Eq;

namespace LotusSound.Tests;

public class MaintenanceTests
{
    private sealed class Quiet : IAppLog { public void Info(string m) { } public void Warning(string m, Exception? e = null) { } }

    private sealed class Http(Dictionary<string, object> answers) : IHttpFetcher
    {
        public int Calls;
        public Task<string> GetStringAsync(Uri uri, CancellationToken c) { Calls++; return answers.TryGetValue(uri.ToString(), out var v) ? Task.FromResult((string)v) : throw new HttpRequestException("offline"); }
        public Task<byte[]> GetBytesAsync(Uri uri, CancellationToken c) { Calls++; return Task.FromResult((byte[])answers[uri.ToString()]); }
    }

    private const string Api = "https://api.github.com/repos/owner/lotus-sound/releases/latest";
    private const string Setup = "https://github.com/owner/lotus-sound/releases/download/v0.9.0/Lotus-Sound-Setup-0.9.0.exe";

    private static string Release(string tag = "v0.9.0", string setup = Setup) => $$"""
        {"tag_name":"{{tag}}","html_url":"https://github.com/owner/lotus-sound/releases/tag/{{tag}}","body":"notas",
         "assets":[{"name":"Lotus-Sound-Setup-0.9.0.exe","browser_download_url":"{{setup}}"},
                   {"name":"Lotus-Sound-Setup-0.9.0.exe.sha256","browser_download_url":"{{setup}}.sha256"}]}
        """;

    [Fact]
    public async Task Without_a_repository_updates_are_not_verified_and_nothing_is_fetched()
    {
        var http = new Http([]);
        var (result, release) = await new UpdateService(http, "", new Version(0, 9, 0)).CheckAsync(CancellationToken.None);
        Assert.Equal(CheckState.NotVerified, result.State);
        Assert.Equal("no-repository", result.Reason);
        Assert.Null(release);
        Assert.Equal(0, http.Calls);
        Assert.Equal("offline", (await new UpdateService(http, "owner/lotus-sound", new Version(0, 9)).CheckAsync(CancellationToken.None)).Result.Reason);
    }

    [Fact]
    public async Task A_newer_release_is_found_and_the_installer_is_kept_only_when_the_sha256_matches()
    {
        var bytes = "MZ fake installer"u8.ToArray();
        var hash = Convert.ToHexString(SHA256.HashData(bytes));
        var http = new Http(new() { [Api] = Release(), [Setup] = bytes, [Setup + ".sha256"] = hash.ToLowerInvariant() + "  Lotus-Sound-Setup-0.9.0.exe\n" });
        var service = new UpdateService(http, "owner/lotus-sound", new Version(0, 1, 0));
        var (result, release) = await service.CheckAsync(CancellationToken.None);
        Assert.Equal("available", result.Reason);
        Assert.Equal(new Version(0, 9, 0), release!.Version);
        var folder = Path.Combine(Path.GetTempPath(), "ls-upd-" + Guid.NewGuid());
        var (ok, path) = await service.DownloadAsync(release, folder, CancellationToken.None);
        Assert.Equal(CheckState.Ok, ok.State);
        Assert.Equal(bytes, File.ReadAllBytes(path!));

        var bad = new Http(new() { [Api] = Release(), [Setup] = "tampered"u8.ToArray(), [Setup + ".sha256"] = hash });
        var (fail, none) = await new UpdateService(bad, "owner/lotus-sound", new Version(0, 1)).DownloadAsync(release, folder, CancellationToken.None);
        Assert.Equal("sha-mismatch", fail.Reason);
        Assert.Null(none);

        Assert.Equal("latest", (await new UpdateService(http, "owner/lotus-sound", new Version(0, 9, 0)).CheckAsync(CancellationToken.None)).Result.Reason);
        var elsewhere = UpdateService.Parse(Release(setup: "https://example.com/x.exe"))!;
        Assert.Equal("host", (await service.DownloadAsync(elsewhere, folder, CancellationToken.None)).Result.Reason);
        Assert.Null(UpdateService.Parse("{\"tag_name\":\"nightly\"}"));
    }

    [Fact]
    public async Task Restore_all_runs_every_step_records_results_and_turns_exceptions_into_failures()
    {
        var store = new MemoryStore();
        var journal = new OperationJournal(store, TimeProvider.System);
        var results = await RestoreAll.RunAsync(
        [
            new("lock", _ => Task.FromResult(CheckResult.Ok())),
            new("startup", _ => throw new InvalidOperationException("boom")),
            new("automation", _ => Task.FromResult(CheckResult.Ok("nothing"))),
        ], journal, CancellationToken.None);
        Assert.Equal([CheckState.Ok, CheckState.Failure, CheckState.Ok], results.Select(r => r.Result.State));
        var record = Assert.Single(store.List(10));
        Assert.Equal(RestoreAll.Module, record.Module);
        Assert.Equal(CheckState.Failure, record.VerificationState);
        Assert.Contains("boom", record.AfterJson);
    }

    [Fact]
    public async Task Removing_from_the_APO_takes_only_our_include_line_out_and_is_journaled()
    {
        var root = Path.Combine(Path.GetTempPath(), "ls-apo-" + Guid.NewGuid());
        var host = new FakeApoHost(root);
        Directory.CreateDirectory(Path.Combine(root, "config"));
        File.WriteAllText(Path.Combine(root, "config", "config.txt"), "Preamp: -3 dB\nInclude: example.txt\n");
        var store = new MemoryStore();
        var service = new EqualizerService(host, new OperationJournal(store, TimeProvider.System), new Quiet(), Path.Combine(root, "backups"));
        Assert.Equal("nothing", (await service.RemoveAsync(CancellationToken.None)).Reason);
        Assert.Equal(EqApplyOutcome.Applied, await service.ApplyAsync(EqPresets.BuiltIn(k => k)[1], null, CancellationToken.None));
        var removed = await service.RemoveAsync(CancellationToken.None);
        Assert.Equal(CheckState.Ok, removed.State);
        Assert.Equal("Preamp: -3 dB\nInclude: example.txt\n", host.ReadConfig());
        Assert.StartsWith("#", host.ReadOurs());
        Assert.Contains(store.List(10), r => r.Kind == "remove" && r.Status == OperationStatus.Verified);
        Assert.Equal("a\r\nb\r\n", ApoConfig.WithoutInclude(ApoConfig.WithInclude("a\r\nb\r\n")));
    }

    [Fact]
    public void The_checksum_must_be_the_one_published_for_the_chosen_installer()
    {
        var json = """
            {"tag_name":"v1.2.0","html_url":"https://github.com/o/r/releases/tag/v1.2.0","assets":[
             {"name":"Other.exe.sha256","browser_download_url":"https://github.com/o/r/other.sha256"},
             {"name":"Lotus-Sound-Setup-1.2.0.exe","browser_download_url":"https://github.com/o/r/setup.exe"},
             {"name":"Other.exe","browser_download_url":"https://github.com/o/r/other.exe"},
             {"name":"Lotus-Sound-Setup-1.2.0.exe.sha256","browser_download_url":"https://github.com/o/r/setup.sha256"}]}
            """;
        var release = UpdateService.Parse(json)!;
        Assert.Equal("https://github.com/o/r/setup.exe", release.Setup!.ToString());
        Assert.Equal("https://github.com/o/r/setup.sha256", release.Sha256!.ToString());
        // Two installers and none named for this version: nothing is guessed.
        Assert.Null(UpdateService.Parse(json.Replace("Lotus-Sound-Setup-1.2.0.exe\"", "Lotus-Sound-Setup-1.1.0.exe\""))!.Setup);
    }

    [Fact]
    public async Task Automatic_check_runs_at_most_once_in_12_hours_and_can_be_turned_off()
    {
        var settings = new Settings();
        var http = new Http(new() { [Api] = Release("v0.9.0") });
        var vm = new MaintenanceViewModel(settings, new LotusSound.Core.Localization.TextCatalog("pt-BR"), new OperationJournal(new MemoryStore(), TimeProvider.System),
            () => [], new UpdateService(http, "owner/lotus-sound", new Version(0, 9, 0)), Path.GetTempPath());
        Assert.True(vm.AutoCheck);
        Assert.False(vm.AutoInstall); // installing by itself is off until the user turns it on
        Assert.True(vm.DueForCheck(DateTimeOffset.UtcNow));
        await vm.CheckAsync();
        Assert.False(vm.DueForCheck(DateTimeOffset.UtcNow.AddHours(11)));
        Assert.True(vm.DueForCheck(DateTimeOffset.UtcNow.AddHours(13)));
        vm.AutoCheck = false;
        Assert.False(vm.DueForCheck(DateTimeOffset.UtcNow.AddDays(3)));
        var none = new MaintenanceViewModel(new Settings(), new LotusSound.Core.Localization.TextCatalog("pt-BR"), new OperationJournal(new MemoryStore(), TimeProvider.System),
            () => [], new UpdateService(http, "", new Version(0, 9, 0)), Path.GetTempPath());
        Assert.False(none.DueForCheck(DateTimeOffset.UtcNow)); // no repository, nothing to ask
    }

    private sealed class Settings : ISettingsStore
    {
        private readonly Dictionary<string, string> values = [];
        public string? Get(string key) => values.GetValueOrDefault(key);
        public void Set(string key, string value) => values[key] = value;
    }

    [Theory]
    [InlineData("en-US", "pt-BR", "pt-PT", "en-US")]
    [InlineData(null, "pt-BR", "en-GB", "pt-BR")]
    [InlineData(null, "", "en-GB", "en-GB")]
    [InlineData(null, "xx", "pt-BR", "pt-BR")]
    public void Language_argument_beats_the_saved_choice_which_beats_Windows(string? argument, string? saved, string windows, string expected) =>
        Assert.Equal(expected, MaintenanceViewModel.Resolve(argument, saved, windows));
}
