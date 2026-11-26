using System;
using System.Text.Json;

namespace AslHelp.Plugins.Options;

/// <summary>
///     Binds the root keys of 1 options type of a plugin.
/// </summary>
internal interface IOptionsPart
{
    /// <summary>
    ///     Gets the options type.
    /// </summary>
    Type OptionsType { get; }

    /// <summary>
    ///     Binds the options and checks their values.
    /// </summary>
    /// <param name="root">The options as 1 JSON object.</param>
    /// <param name="subject">The subject of the message of a failed check, like <c>The file</c>.</param>
    /// <param name="otherKeys">The root keys that belong to any other part.</param>
    /// <returns>
    ///     The options.
    /// </returns>
    /// <exception cref="JsonException">
    ///     An option has a value that its type or its check refuses or a nested object has an unknown key.
    /// </exception>
    object Bind(JsonElement root, string subject, string[] otherKeys);

    /// <summary>
    ///     Keeps bound options as the value of the part.
    /// </summary>
    /// <param name="options">The options that <see cref="Bind"/> returned.</param>
    void Commit(object options);
}
