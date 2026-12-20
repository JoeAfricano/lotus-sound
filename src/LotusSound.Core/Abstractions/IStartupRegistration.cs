namespace LotusSound.Core.Abstractions;

/// <summary>Iniciar com o Windows (off by default). Only this user's sign-in, never for every user, never as administrator.</summary>
public interface IStartupRegistration
{
    /// <summary>Read from Windows each time (the user may remove it in Task Manager).</summary>
    bool IsEnabled { get; }

    /// <summary>Writes or removes the entry and reads it back: true only when Windows now says what was asked.</summary>
    bool SetEnabled(bool enabled);
}
