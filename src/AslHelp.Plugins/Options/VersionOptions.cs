using AslHelp.Options;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;

namespace AslHelp.Plugins.Options;

/// <summary>
///     Represents 1 game version of the <c>versions</c> option.
/// </summary>
/// <remarks>
///     A version matches when the hash and the memory size it sets match its module.
/// </remarks>
[RequiredAnyOf(nameof(Hash), nameof(MemorySize))]
internal sealed class VersionOptions
{
    /// <summary>
    ///     Gets or sets the SHA256 hash of the module file as 64 hex digits.
    /// </summary>
    [Description("The SHA256 hash of the module file as 64 hex digits.")]
    [RegularExpression("[0-9a-fA-F]{64}")]
    public string? Hash { get; set; }

    /// <summary>
    ///     Gets or sets the size of the module in memory, like <c>ModuleMemorySize</c> in LiveSplit.
    /// </summary>
    [Description("The size of the module in memory, like ModuleMemorySize in LiveSplit.")]
    public int? MemorySize { get; set; }

    /// <summary>
    ///     Gets or sets the name of the module to check or <see langword="null"/> for the main module.
    /// </summary>
    [Description("The name of the module to check. The default is the main module.")]
    public string? Module { get; set; }

    /// <summary>
    ///     Gets or sets the name of the version. 2 entries can have the same name, like the Steam and the GOG build of 1 version.
    /// </summary>
    [Description("The name of the version. 2 entries can have the same name, like the Steam and the GOG build of 1 version.")]
    [Required]
    public string Version { get; set; } = null!;
}
