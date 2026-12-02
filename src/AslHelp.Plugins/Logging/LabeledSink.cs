using AslHelp.Logging;

namespace AslHelp.Plugins.Logging;

/// <summary>
///     Writes each line to another sink with a label in front of the message, like <c>[asl-help] version: 1.0</c>.
/// </summary>
/// <remarks>
///     The plugin and the script write to the same sinks through 2 loggers, so the label shows which of them wrote a line.
///     Disposing this sink doesn't dispose the other sink, because both loggers write to it.
/// </remarks>
/// <param name="label">The label, like <c>asl-help</c> or the game name.</param>
/// <param name="sink">The sink that writes the labeled lines.</param>
internal sealed class LabeledSink(
    string label,
    ILogSink sink) : ILogSink
{
    private readonly string _prefix = "[" + label + "] ";

    /// <inheritdoc/>
    public LogLevel MinimumLevel => sink.MinimumLevel;

    /// <inheritdoc/>
    public void Write(in LogEvent logEvent)
    {
        sink.Write(logEvent with { Message = _prefix + logEvent.Message });
    }

    /// <inheritdoc/>
    public void Dispose()
    {
    }
}
