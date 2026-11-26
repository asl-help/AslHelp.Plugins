using AslHelp.Logging;
using AslHelp.Options;
using System.Collections.Generic;
using System.ComponentModel;

namespace AslHelp.Plugins.Options;

/// <summary>
///     Represents the options that every plugin has.
/// </summary>
[Options]
internal sealed class PluginOptions
{
    private const string DefaultLogLevel = "information";

    /// <summary>
    ///     Gets or sets the name of the game in the log lines and the default log file name.
    /// </summary>
    [Description("The name of the game in the log lines and the default log file name. The default is the name of the script file.")]
    public string? GameName { get; set; }

    /// <summary>
    ///     Gets or sets the log files to open. <see langword="null"/> sets an empty list, like a JSON <c>null</c> in the file.
    /// </summary>
    [Description("The log files to open, in the folder of the script.")]
    public List<LogFileOptions> LogFiles { get; set => field = value ?? []; } = [];

    /// <summary>
    ///     Gets or sets the lowest level of a log line that reaches the LiveSplit log. <see langword="null"/> sets the default.
    /// </summary>
    [Choice(typeof(LogLevel))]
    [Description("The lowest level of a log line that reaches the LiveSplit log.")]
    public string LogLevel { get; set => field = value ?? DefaultLogLevel; } = DefaultLogLevel;

    /// <summary>
    ///     Gets or sets the settings to add, by id. <see langword="null"/> sets an empty dictionary.
    /// </summary>
    [Description("The settings to add, by id.")]
    public Dictionary<string, SettingOptions> Settings { get; set => field = value ?? []; } = [];

    /// <summary>
    ///     Gets or sets the game versions to detect, by name. <see langword="null"/> sets an empty dictionary.
    /// </summary>
    [Description("The game versions to detect, by name. The 1st version that matches wins.")]
    public Dictionary<string, VersionOptions> Versions { get; set => field = value ?? []; } = [];
}
