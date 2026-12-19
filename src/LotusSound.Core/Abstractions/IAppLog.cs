namespace LotusSound.Core.Abstractions;

/// <summary>Core-side log without a logging library dependency. Infrastructure writes it to the Serilog file.</summary>
public interface IAppLog
{
    void Info(string message);
    void Warning(string message, Exception? exception = null);
}
