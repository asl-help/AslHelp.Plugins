namespace AslHelp.Plugins.Settings;

/// <summary>
///     Represents a check box in the settings of a script.
/// </summary>
/// <param name="Id">The id the script reads the setting with, like <c>settings["boss"]</c>.</param>
/// <param name="Label">The text next to the check box.</param>
/// <param name="Parent">The id of the parent setting or <see langword="null"/> for a top-level setting.</param>
/// <param name="Enabled">Whether the check box starts checked.</param>
/// <param name="ToolTip">The text shown on hover or <see langword="null"/> for none.</param>
internal sealed record Setting(
    string Id,
    string Label,
    string? Parent,
    bool Enabled,
    string? ToolTip);
