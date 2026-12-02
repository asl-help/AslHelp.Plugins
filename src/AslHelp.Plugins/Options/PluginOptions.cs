using AslHelp.Logging;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;

namespace AslHelp.Plugins.Options;

/// <summary>
///     Represents the options that every plugin has.
/// </summary>
internal sealed class PluginOptions
{
    /// <summary>
    ///     Gets or sets the name of the game in the log lines and the default log file name.
    /// </summary>
    [Description("The name of the game in the log lines and the default log file name. The default is the name of the script file.")]
    public string? GameName { get; set; }

    /// <summary>
    ///     Gets or sets the log files to open. <see langword="null"/> sets an empty list, like a JSON <c>null</c> in the file.
    /// </summary>
    [AllowNull]
    [Description("The log files to open, in the folder of the script.")]
    public List<LogFileOptions> LogFiles { get; set => field = value ?? []; } = [];

    /// <summary>
    ///     Gets or sets the lowest level of a log line that reaches the LiveSplit log or <see langword="null"/> for <c>information</c>.
    /// </summary>
    [Description("The lowest level of a log line that reaches the LiveSplit log. The default is information.")]
    public LogLevel? LogLevel { get; set; }

    /// <summary>
    ///     Gets or sets the settings to add, by id. <see langword="null"/> sets an empty dictionary.
    /// </summary>
    [AllowNull]
    [Description("The settings to add, by id.")]
    public Dictionary<string, SettingOptions> Settings { get; set => field = value ?? []; } = [];

    /// <summary>
    ///     Gets or sets the game versions to detect, in order. <see langword="null"/> sets an empty list.
    /// </summary>
    [AllowNull]
    [Description("The game versions to detect, in order. The 1st version that matches wins.")]
    public List<VersionOptions> Versions { get; set => field = value ?? []; } = [];
}
