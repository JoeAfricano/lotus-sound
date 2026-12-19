using LotusSound.Core.Abstractions;
using Serilog;

namespace LotusSound.Infrastructure.Logging;

public sealed class SerilogAppLog : IAppLog
{
    public void Info(string message) => Log.Information("{Message}", message);
    public void Warning(string message, Exception? exception = null) => Log.Warning(exception, "{Message}", message);
}
