using AslHelp.Logging;
using AslHelp.Memory.Watching;
using AslHelp.Plugins.Logging;

namespace AslHelp.Plugins.Watching;

/// <summary>
///     Checks the watcher of a source and logs why it fails.
/// </summary>
/// <remarks>
///     Reads <see cref="Watcher.Error"/>, the error of the latest read, which doesn't read the game.
/// </remarks>
/// <param name="name">The name of the watcher in the registry.</param>
/// <param name="watcher">The watcher of the source.</param>
internal sealed class WatcherCheck(
    string name,
    Watcher watcher)
{
    private ResultError? _error;
    private string? _reason;

    /// <summary>
    ///     Logs the reason of the latest read of the watcher when it changed.
    /// </summary>
    /// <remarks>
    ///     Logs a warning with a new reason and an information line when the watcher reads again after a failure.
    /// </remarks>
    /// <param name="log">The log of the plugin.</param>
    public void Check(PluginLog log)
    {
        // Skip the same error, because the watcher keeps it until its next read and its message can format on each get.
        var error = watcher.Error;
        if (ReferenceEquals(error, _error))
        {
            return;
        }

        _error = error;

        // Compare the reasons, because an error like ExceptionError doesn't equal the one of the read before.
        string? reason = error?.Message;
        if (reason == _reason)
        {
            return;
        }

        _reason = reason;
        if (reason is null)
        {
            log.Write(LogLevel.Information, "watcher " + name + ": ok");
        }
        else
        {
            log.Write(LogLevel.Warning, "watcher " + name + ": " + reason);
        }
    }
}
