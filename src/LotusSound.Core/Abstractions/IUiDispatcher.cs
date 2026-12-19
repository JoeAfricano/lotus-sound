namespace LotusSound.Core.Abstractions;

/// <summary>Runs work on the UI thread. The App implementation logs any exception with file:line instead of crashing.</summary>
public interface IUiDispatcher
{
    bool Post(Action action);
}
