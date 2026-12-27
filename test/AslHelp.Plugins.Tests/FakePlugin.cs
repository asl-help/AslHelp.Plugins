using AslHelp.Logging;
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

    /// <summary>
    ///     Writes a value as 1 line at a level, like an engine plugin does through the protected <see cref="PluginBase.Log(LogLevel, object?)"/>.
    /// </summary>
    /// <param name="level">The level of the line.</param>
    /// <param name="value">The value.</param>
    public void LogAt(LogLevel level, object? value)
    {
        Log(level, value);
    }

    /// <summary>
    ///     Calls <see cref="PluginBase.Update()"/> several times.
    /// </summary>
    /// <param name="count">The number of calls.</param>
    public void Update(int count)
    {
        for (int i = 0; i < count; i++)
        {
            Update();
        }
    }
}
