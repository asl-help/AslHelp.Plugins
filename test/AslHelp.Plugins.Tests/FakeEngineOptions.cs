namespace AslHelp.Plugins.Tests;

/// <summary>
///     Represents the options an engine part adds to the options of a plugin.
/// </summary>
internal sealed class FakeEngineOptions
{
    /// <summary>
    ///     Gets or sets the backend of the engine.
    /// </summary>
    public FakeBackend EngineBackend { get; set; } = FakeBackend.Native;

    /// <summary>
    ///     Gets or sets the version of the engine.
    /// </summary>
    public string? EngineVersion { get; set; }
}

/// <summary>
///     Represents the backends of the fake engine.
/// </summary>
internal enum FakeBackend
{
    Native,
    Managed,
}
