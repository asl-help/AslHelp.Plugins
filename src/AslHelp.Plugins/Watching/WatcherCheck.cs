using AslHelp.Engines.Errors;
using AslHelp.Logging;
using AslHelp.Memory.Watching;
using AslHelp.Plugins.Logging;
using LiveSplitWatcher = LiveSplit.ComponentUtil.MemoryWatcher;

namespace AslHelp.Plugins.Watching;

/// <summary>
///     Logs why the reads of 1 watcher fail, once per reason.
/// </summary>
internal sealed class WatcherCheck
{
    private ResultError? _error;
    private string? _reason;

    /// <summary>
    ///     Logs the reason of the latest read of the watcher when it changed.
    /// </summary>
    /// <remarks>
    ///     Logs an error for a path that doesn't fit the classes of the game, like a misspelled member, a warning with any other
    ///     new reason and an information line when the watcher reads again after a failure.
    /// </remarks>
    /// <param name="log">The log of the plugin.</param>
    /// <param name="liveSplitWatcher">The LiveSplit watcher, whose name starts the line.</param>
    /// <param name="watcher">The watcher of AslHelp.Memory, whose text starts the line when the LiveSplit watcher doesn't have a name.</param>
    public void Check(PluginLog log, LiveSplitWatcher liveSplitWatcher, Watcher watcher)
    {
        var error = watcher.Error;

        // Skip the same error, because the watcher keeps it until its next read and its message can format on each get.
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

        // Build the label only for a line, because the text of a watcher allocates.
        _reason = reason;
        string label = liveSplitWatcher.Name ?? watcher.ToString();
        if (reason is null)
        {
            log.Write(LogLevel.Information, "watcher " + label + ": ok");
        }
        else
        {
            var level = error is MemberPathError { IsShapeMismatch: true } ? LogLevel.Error : LogLevel.Warning;
            log.Write(level, "watcher " + label + ": " + reason);
        }
    }
}
