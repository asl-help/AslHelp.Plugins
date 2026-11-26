using AslHelp.Plugins.Options;

namespace AslHelp.Plugins.Tests;

/// <summary>
///     Provides a plugin over a script host that a test sets by hand, with the options of a fake engine.
/// </summary>
internal sealed class FakePlugin : PluginBase
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="FakePlugin"/> class.
    /// </summary>
    /// <param name="scriptHost">The script host.</param>
    public FakePlugin(FakeScriptHost scriptHost)
        : base(scriptHost)
    {
        EngineOptions = AddOptions<FakeEngineOptions>();
    }

    /// <summary>
    ///     Gets the options of the fake engine.
    /// </summary>
    public OptionsPart<FakeEngineOptions> EngineOptions { get; }
}
