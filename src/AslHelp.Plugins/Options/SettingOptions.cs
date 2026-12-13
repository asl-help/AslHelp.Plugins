using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;

namespace AslHelp.Plugins.Options;

/// <summary>
///     Represents 1 setting of the <c>settings</c> option and the settings under it.
/// </summary>
internal sealed class SettingOptions
{
    /// <summary>
    ///     Gets or sets the settings under this one, by id. <see langword="null"/> sets an empty dictionary.
    /// </summary>
    [AllowNull]
    [Description("The settings under this one, by id.")]
    public Dictionary<string, SettingOptions> Children { get; set => field = value ?? []; } = [];

    /// <summary>
    ///     Gets or sets a value indicating whether the check box starts checked.
    /// </summary>
    [Description("Whether the check box starts checked.")]
    public bool Enabled { get; set; } = true;

    /// <summary>
    ///     Gets or sets the text next to the check box or <see langword="null"/> for the id.
    /// </summary>
    [Description("The text next to the check box. The default is the id.")]
    public string? Label { get; set; }

    /// <summary>
    ///     Gets or sets the text shown on hover.
    /// </summary>
    [Description("The text shown on hover.")]
    public string? ToolTip { get; set; }
}
