using System.Globalization;
using System.Resources;
using CommunityToolkit.Mvvm.ComponentModel;

namespace LotusSound.Core.Localization;

public interface ITextCatalog
{
    string Language { get; }
    string this[string key] { get; }
    string Format(string key, params object[] arguments);
    void SetLanguage(string language);
}

/// <summary>Same shape as the Lotus TextCatalog: pt-BR is the neutral language, en-US a satellite.</summary>
public sealed class TextCatalog : ObservableObject, ITextCatalog
{
    public static readonly ResourceManager Resources = new("LotusSound.Core.Localization.Strings", typeof(TextCatalog).Assembly);
    private CultureInfo culture;
    public string Language => culture.Name;
    public TextCatalog(string language = "pt-BR") => culture = Resolve(language);
    public string this[string key] => Resources.GetString(key, culture) ?? throw new MissingManifestResourceException($"Missing resource: {key}");
    public string Format(string key, params object[] arguments) => string.Format(culture, this[key], arguments);
    public void SetLanguage(string language)
    {
        var next = Resolve(language);
        if (next.Name == culture.Name) return;
        culture = next;
        OnPropertyChanged(nameof(Language));
        OnPropertyChanged("Item[]");
    }
    private static CultureInfo Resolve(string language) =>
        CultureInfo.GetCultureInfo(language.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "en-US" : "pt-BR");
}
