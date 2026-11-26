using AslHelp.Logging;
using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace AslHelp.Plugins.Logging;

/// <summary>
///     Writes log lines through <see cref="Trace"/>, the way <c>print</c> of a LiveSplit script does.
/// </summary>
/// <remarks>
///     LiveSplit also writes warnings and errors of <see cref="Trace"/> to the Windows event log. A listener that throws
///     loses the line, but the log files still get it.
/// </remarks>
/// <param name="minimumLevel">The lowest level to write.</param>
internal sealed class TraceSink(
    LogLevel minimumLevel) : ILogSink
{
    // Leave the timestamp out, because LiveSplit stamps the lines of its log itself.
    private readonly LogFormatter _formatter = LogFormatter.Create(minimumLevel, includeTimestamp: false);

    /// <inheritdoc/>
    public LogLevel MinimumLevel { get; } = minimumLevel;

    // Catch every exception like the Log class of LiveSplit does, because a listener can throw anything and the file sinks
    // after this sink still need the line. The event log listener of a Debug LiveSplit throws on each warning.
    /// <inheritdoc/>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A trace listener can throw anything.")]
    public void Write(in LogEvent logEvent, int indent)
    {
        string line = _formatter(in logEvent, indent);

        try
        {
            switch (logEvent.Level)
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
        catch (Exception)
        {
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
    }
}
