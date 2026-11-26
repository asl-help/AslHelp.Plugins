using AslHelp.Engines.Profiles;
using AslHelp.Engines.Unreal;
using AslHelp.Options;
using System.Collections.Generic;
using System.ComponentModel;

namespace AslHelp.Plugins.Unreal.Options;

/// <summary>
///     Represents the <c>unreal</c> option.
/// </summary>
[Options]
internal sealed class UnrealOptions
{
    /// <summary>
    ///     Gets or sets the build configuration of the game or <see langword="null"/> to read it from the name of the executable.
    /// </summary>
    [Choice(typeof(UnrealConfiguration))]
    [Description("The build configuration of the game, which picks the profile document. The default reads it from the name of the executable.")]
    public string? Configuration { get; set; }

    /// <summary>
    ///     Gets or sets whether the plugin takes the nearest document when no document lists the version of the game,
    ///     or <see langword="null"/> to take it.
    /// </summary>
    [Choice(typeof(ProfileGuessHandling))]
    [Description("Whether the plugin takes the nearest document when no document lists the version of the game. The default allows it and logs a warning.")]
    public string? Guess { get; set; }

    /// <summary>
    ///     Gets or sets the paths of more profile documents, relative to the script. <see langword="null"/> sets an empty list.
    /// </summary>
    [Description("The paths of more profile documents, relative to the script. They win over the shipped documents for the versions they list.")]
    public List<string> Profiles { get; set => field = value ?? []; } = [];

    /// <summary>
    ///     Gets or sets the engine version of the game or <see langword="null"/> to read it from the executable.
    /// </summary>
    [UnrealVersion]
    [Description("The engine version of the game, like 4.27.2, for an executable without an engine version stamp.")]
    public string? Version { get; set; }
}
