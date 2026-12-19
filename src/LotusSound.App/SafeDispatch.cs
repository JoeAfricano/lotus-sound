using Microsoft.UI.Dispatching;
using Serilog;

namespace LotusSound.App;

// Lesson from Lotus: work queued with DispatcherQueue.TryEnqueue skips Application.UnhandledException. An exception
// there becomes a "stowed exception" and Windows ends the app at once with nothing in the log. Every queued callback
// goes through here so the error is logged with file:line and the app keeps running.
public static class SafeDispatch
{
    public static bool TryEnqueueSafe(this DispatcherQueue queue, Action action,
        [System.Runtime.CompilerServices.CallerFilePath] string file = "", [System.Runtime.CompilerServices.CallerLineNumber] int line = 0) =>
        queue.TryEnqueue(() => Run(action, file, line));

    public static bool TryEnqueueSafe(this DispatcherQueue queue, DispatcherQueuePriority priority, Action action,
        [System.Runtime.CompilerServices.CallerFilePath] string file = "", [System.Runtime.CompilerServices.CallerLineNumber] int line = 0) =>
        queue.TryEnqueue(priority, () => Run(action, file, line));

    public static bool TryEnqueueSafe(this DispatcherQueue queue, Func<Task> action,
        [System.Runtime.CompilerServices.CallerFilePath] string file = "", [System.Runtime.CompilerServices.CallerLineNumber] int line = 0) =>
        queue.TryEnqueue(async () =>
        {
            try { await action(); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Report(ex, file, line); }
        });

    public static void Run(Action action, string file, int line)
    {
        try { action(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Report(ex, file, line); }
    }

    private static void Report(Exception ex, string file, int line) =>
        Log.Error(ex, "UI callback failed at {Where}; Lotus Sound keeps running", $"{Path.GetFileName(file)}:{line}");
}

public sealed class UiDispatcher(DispatcherQueue queue) : LotusSound.Core.Abstractions.IUiDispatcher
{
    public bool Post(Action action) => queue.TryEnqueueSafe(DispatcherQueuePriority.Low, action);
}
