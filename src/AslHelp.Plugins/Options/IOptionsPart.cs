using System;

namespace AslHelp.Plugins.Options;

/// <summary>
///     Keeps the options of 1 options type of a plugin.
/// </summary>
internal interface IOptionsPart
{
    /// <summary>
    ///     Gets the options type.
    /// </summary>
    Type OptionsType { get; }

    /// <summary>
    ///     Keeps read options as the value of the part.
    /// </summary>
    /// <param name="options">The options of <see cref="OptionsType"/>.</param>
    void Commit(object options);
}
