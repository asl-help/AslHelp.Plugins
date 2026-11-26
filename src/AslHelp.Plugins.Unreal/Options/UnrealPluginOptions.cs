using AslHelp.Options;
using System.ComponentModel;

namespace AslHelp.Plugins.Unreal.Options;

/// <summary>
///     Represents the options that the Unreal plugin adds to the options of the base.
/// </summary>
[Options]
internal sealed class UnrealPluginOptions
{
    /// <summary>
    ///     Gets or sets the options of the engine. <see langword="null"/> sets the defaults, like a JSON <c>null</c> in the file.
    /// </summary>
    [Description("The options of the Unreal engine.")]
    public UnrealOptions Unreal { get; set => field = value ?? new(); } = new();
}
