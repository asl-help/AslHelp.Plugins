using AslHelp.Logging;
using AslHelp.Options;
using System.ComponentModel;

namespace AslHelp.Plugins.Options;

/// <summary>
///     Represents 1 log file of the <c>logFiles</c> option.
/// </summary>
[Options]
internal sealed class LogFileOptions
{
    /// <summary>
    ///     Gets or sets the number of lines to erase from the start of the file when it grows past <see cref="MaxLines"/>.
    /// </summary>
    [Description("The number of lines to erase from the start of the file when it grows past maxLines.")]
    public int LinesToErase { get; set; } = 512;

    /// <summary>
    ///     Gets or sets the lowest level of a line in the file or <see langword="null"/> for the <c>logLevel</c> of the plugin.
    /// </summary>
    [Choice(typeof(LogLevel))]
    [Description("The lowest level of a line in the file. The default is the logLevel of the plugin.")]
    public string? LogLevel { get; set; }

    /// <summary>
    ///     Gets or sets the number of lines the file can have before the oldest lines get erased.
    /// </summary>
    [Description("The number of lines the file can have before the oldest lines get erased.")]
    public int MaxLines { get; set; } = 4096;

    /// <summary>
    ///     Gets or sets the path of the file or <see langword="null"/> for the game name with <c>.log</c>.
    /// </summary>
    [Description("The path of the file, relative to the script. The default is the game name with .log.")]
    public string? Path { get; set; }
}
