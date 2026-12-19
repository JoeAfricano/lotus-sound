namespace LotusSound.Core.Abstractions;

/// <summary>Small app preferences (settings table). Missing key = the safe default chosen by the caller.</summary>
public interface ISettingsStore
{
    string? Get(string key);
    void Set(string key, string value);
}
