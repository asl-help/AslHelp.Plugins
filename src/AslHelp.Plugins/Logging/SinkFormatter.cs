using AslHelp.Logging;

namespace AslHelp.Plugins.Logging;

/// <summary>
///     Creates the formatter of a sink from its minimum level.
/// </summary>
internal static class SinkFormatter
{
    /// <summary>
    ///     Creates a formatter that leaves the level out of the information lines of a sink at the information level.
    /// </summary>
    /// <remarks>
    ///     Warnings and errors always have their level. A sink at another level writes it in every line.
    /// </remarks>
    /// <param name="minimumLevel">The lowest level the sink writes.</param>
    /// <param name="includeTimestamp">Whether a line starts with its timestamp.</param>
    /// <returns>
    ///     The formatter.
    /// </returns>
    public static LogFormatter Create(
        LogLevel minimumLevel,
        bool includeTimestamp)
    {
        var withLevel = LogFormatter.Create(minimumLevel, includeTimestamp);
        if (minimumLevel != LogLevel.Information)
        {
            return withLevel;
        }

        var withoutLevel = LogFormatter.Create(includeTimestamp ? LogParts.Timestamp : LogParts.None);

        return (in logEvent) => logEvent.Level == LogLevel.Information
            ? withoutLevel(in logEvent)
            : withLevel(in logEvent);
    }
}
