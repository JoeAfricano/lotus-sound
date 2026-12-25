using LotusSound.Core.Abstractions;
using LotusSound.Core.Automation;
using LotusSound.Core.Domain;
using LotusSound.Core.Localization;
using LotusSound.Core.Profiles;
using Xunit;

namespace LotusSound.Tests;

public class SoundProfileTests
{
    private sealed class Store : ISettingsStore
    {
        public readonly Dictionary<string, string> Values = [];
        public string? Get(string key) => Values.GetValueOrDefault(key);
        public void Set(string key, string value) => Values[key] = value;
    }

    private sealed class Log : IAppLog { public void Info(string message) { } public void Warning(string message, Exception? exception = null) { } }

    private sealed class Actions(params CheckResult[] results) : IAutomationActions
    {
        public readonly List<AutomationAction> Ran = [];
        private int next;
        public Task<CheckResult> RunAsync(AutomationAction action, CancellationToken cancellation) { Ran.Add(action); return Task.FromResult(results[next++]); }
    }

    private static SoundProfilesViewModel Model(Store store, Actions actions) =>
        new(actions, null!, store, new TextCatalog("pt-BR"), new Log(), Path.Combine(Path.GetTempPath(), "ls-covers-test"));

    [Fact]
    public async Task A_profile_switches_the_output_first_then_the_preset_and_becomes_the_active_one()
    {
        var store = new Store(); var actions = new Actions(CheckResult.Ok("Fone"), CheckResult.Ok("Passos"));
        var vm = Model(store, actions);
        vm.Load();
        Assert.True(vm.IsEmpty);
        vm.Save(new SoundProfile("a1", "Ranqueada", SoundProfile.Art(0, 0), "realtek:Headphones", "Fone", "footsteps"));
        Assert.Equal("Fone · Passos (FPS competitivo)", Assert.Single(vm.Items).Subtitle);

        Assert.True(await vm.ActivateAsync(vm.Items[0].Profile));
        Assert.Equal([ActionKind.ActivateOutput, ActionKind.EqPreset], actions.Ran.Select(a => a.Kind));
        Assert.Equal("realtek:Headphones", actions.Ran[0].Target);
        Assert.True(vm.Items[0].Active);
        Assert.Equal("Ranqueada ativo: tudo conferido.", vm.Status);
        Assert.Equal("a1", store.Values[SoundProfileStore.ActiveKey]);
    }

    [Fact]
    public async Task Problems_are_said_plainly_and_nothing_claims_success()
    {
        var store = new Store(); var vm = Model(store, new Actions(CheckResult.NotVerified("output-not-present"), CheckResult.Warning("needs-admin")));
        var p = new SoundProfile("b2", "Filme", SoundProfile.Art(2, 1), "device:x", "Caixa HDMI", "cinema");
        vm.Save(p);
        Assert.False(await vm.ActivateAsync(p));
        Assert.Contains("Caixa HDMI não está ligado agora", vm.Status);
        Assert.Contains("precisa de administrador", vm.Status);
    }

    [Fact]
    public void Edit_keeps_the_id_delete_removes_and_the_list_has_a_limit()
    {
        var store = new Store(); var vm = Model(store, new Actions());
        vm.Save(new SoundProfile("c3", "Música", "art:music:waves", null, null, null));
        vm.Save(new SoundProfile("c3", "Música alta", "art:music:rings", null, null, "music"));
        Assert.Equal("Música alta", Assert.Single(vm.Items).Profile.Name);
        Assert.Equal("Saída atual · Música", vm.Items[0].Subtitle);
        for (var i = 0; i < 20; i++) vm.Save(new SoundProfile("x" + i, "P" + i, "art:neutral:plain", null, null, null));
        Assert.Equal(SoundProfileStore.Max, vm.Items.Count);
        Assert.False(vm.CanAdd);
        vm.Delete("c3");
        Assert.DoesNotContain(vm.Items, i => i.Profile.Id == "c3");
        store.Values[SoundProfileStore.Key] = "not json";
        vm.Load();
        Assert.True(vm.IsEmpty); // a damaged list never breaks Início
    }
}
