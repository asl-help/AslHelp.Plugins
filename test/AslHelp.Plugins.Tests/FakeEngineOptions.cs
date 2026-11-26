using AslHelp.Options;

namespace AslHelp.Plugins.Tests;

/// <summary>
///     Represents the options an engine part adds to the options of a plugin.
/// </summary>
[Options]
internal sealed class FakeEngineOptions
{
    /// <summary>
    ///     Gets or sets the backend of the engine.
    /// </summary>
    [Choice(typeof(FakeBackend))]
    public string EngineBackend { get; set; } = "native";

    /// <summary>
    ///     Gets or sets the version of the engine.
    /// </summary>
    public string? EngineVersion { get; set; }
}

file enum FakeBackend
{
    Native,
    Managed,
}
