using AslHelp.Logging;
using System.Diagnostics;

namespace AslHelp.Plugins.Logging;

/// <summary>
///     Writes log lines through <see cref="Trace"/>, the way <c>print</c> of a LiveSplit script does.
/// </summary>
/// <remarks>
///     LiveSplit also writes warnings and errors of <see cref="Trace"/> to the Windows event log.
/// </remarks>
/// <param name="minimumLevel">The lowest level to write.</param>
internal sealed class TraceSink(
    LogLevel minimumLevel) : ILogSink
{
    /// <inheritdoc/>
    public LogLevel MinimumLevel { get; } = minimumLevel;

    /// <inheritdoc/>
    public void Emit(in LogEvent e, int indent)
    {
        string line = LogFormatter.Plain(in e, indent);

        switch (e.Level)
        {
            case LogLevel.Error:
            {
                Trace.TraceError(line);
                break;
            }
            case LogLevel.Warning:
            {
                Trace.TraceWarning(line);
                break;
            }
            default:
            {
                Trace.TraceInformation(line);
                break;
            }
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
    }
}
