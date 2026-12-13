using AslHelp.Engines.Unreal;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;

namespace AslHelp.Plugins.Unreal.Options;

/// <summary>
///     Represents the <c>unreal</c> option.
/// </summary>
internal sealed class UnrealOptions
{
    /// <summary>
    ///     Gets or sets the build configuration of the game or <see langword="null"/> to read it from the name of the executable.
    /// </summary>
    [Description("The build configuration of the game, which picks the profile document. The default reads it from the name of the executable.")]
    public UnrealConfiguration? Configuration { get; set; }

    /// <summary>
    ///     Gets or sets the paths of more profile documents, relative to the script. <see langword="null"/> sets an empty list.
    /// </summary>
    [AllowNull]
    [Description("The paths of more profile documents, relative to the script. They win over the shipped documents for the versions they list.")]
    public List<string> Profiles { get; set => field = value ?? []; } = [];

    /// <summary>
    ///     Gets or sets the engine version of the game or <see langword="null"/> to read it from the executable.
    /// </summary>
    [UnrealVersion]
    [Description("The engine version of the game, like 4.27.2 or 3.8225 for a UDK build, for an executable without an engine version stamp.")]
    public string? Version { get; set; }
}
