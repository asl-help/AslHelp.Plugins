namespace AslHelp.Plugins.Logging;

/// <summary>
///     Represents the <c>vars.LogFormat</c> of a script, which writes a formatted line to the log.
/// </summary>
/// <param name="format">The composite format string, like <c>"hp: {0}"</c>.</param>
/// <param name="args">The values to format.</param>
public delegate void LogFormatWriter(string format, params object?[] args);
