using System.Runtime.CompilerServices;
using Serilog;
using Serilog.Formatting.Json;

namespace LotusSound.Infrastructure.Logging;

/// <summary>Always-on log, same format as Lotus (JSON lines, daily files, 7 kept, 5 MB each).</summary>
public static class LogSetup
{
    public static void Configure(string folder)
    {
        Directory.CreateDirectory(folder);
        Log.Logger = new LoggerConfiguration()
            .Enrich.FromLogContext()
            .WriteTo.File(new JsonFormatter(), Path.Combine(folder, "lotussound-.jsonl"),
                rollingInterval: RollingInterval.Day, retainedFileCountLimit: 7, fileSizeLimitBytes: 5_000_000, rollOnFileSizeLimit: true)
            .CreateLogger();
    }

    /// <summary>Logs an error with the file and line where it was caught (master prompt 6.1).</summary>
    public static void Error(Exception ex, string message, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) =>
        Log.Error(ex, "{Message} at {Where}", message, $"{Path.GetFileName(file)}:{line}");
}
