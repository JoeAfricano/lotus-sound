using System.Collections;
using System.Globalization;
using LotusSound.Core.Journal;
using LotusSound.Core.Localization;
using LotusSound.Core.ViewModels;

namespace LotusSound.Tests;

public class LocalizationTests
{
    private static Dictionary<string, string> Keys(string culture)
    {
        var set = TextCatalog.Resources.GetResourceSet(culture == "" ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(culture), true, false)
            ?? throw new InvalidOperationException($"No resources for '{culture}'.");
        return set.Cast<DictionaryEntry>().ToDictionary(e => (string)e.Key, e => (string)e.Value!);
    }

    [Fact]
    public void Every_key_exists_in_pt_BR_and_en_US()
    {
        var pt = Keys(""); var en = Keys("en-US");
        Assert.Empty(pt.Keys.Except(en.Keys));
        Assert.Empty(en.Keys.Except(pt.Keys));
    }

    [Fact]
    public void No_text_is_empty_and_placeholders_match()
    {
        var pt = Keys(""); var en = Keys("en-US");
        foreach (var (key, value) in pt)
        {
            Assert.False(string.IsNullOrWhiteSpace(value), key);
            Assert.False(string.IsNullOrWhiteSpace(en[key]), key);
            Assert.Equal(Placeholders(value), Placeholders(en[key]));
        }
        static string Placeholders(string s) => string.Join(",", System.Text.RegularExpressions.Regex.Matches(s, @"\{\d+\}").Select(m => m.Value).Order());
    }

    [Theory]
    [InlineData("pt-BR", "Início", "NÃO VERIFICADO")]
    [InlineData("en-US", "Home", "NOT VERIFIED")]
    public void Shell_builds_every_section_in_both_languages(string language, string home, string notVerified)
    {
        // Lesson from Lotus: a missing text key closes the app. Building the shell resolves every key it uses.
        var shell = new ShellViewModel(new TextCatalog(language), new OperationJournal(new MemoryStore(), TimeProvider.System), DateTimeOffset.UtcNow, "0.1");
        Assert.Equal(8, shell.Items.Count);
        Assert.Equal(home, shell.Items[0].Title);
        Assert.Equal(notVerified, shell.StateNotVerified);
        Assert.Equal(["home", "drivers", "connections", "mixer", "equalizer", "automation", "health", "settings"], shell.Items.Select(i => i.Key));
        Assert.All(shell.Items, i => Assert.Equal("Nav_" + i.Key, i.AutomationId));
    }
}
