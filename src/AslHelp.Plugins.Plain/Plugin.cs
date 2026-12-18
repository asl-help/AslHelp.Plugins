using AslHelp.Plugins;
using AslHelp.Plugins.Hosting;
using System.Diagnostics.CodeAnalysis;

/// <summary>
///     Provides the plugin of a LiveSplit script for a game without an engine plugin, with the memory, the watchers, the logs,
///     the settings, the options, the versions and the timer of <see cref="PluginBase"/>.
/// </summary>
/// <remarks>
///     A script creates it with <c>Assembly.Load(File.ReadAllBytes("Components/asl-help-plain")).CreateInstance("Plugin")</c>.
/// </remarks>
[SuppressMessage("Design", "CA1050:Declare types in namespaces", Justification = "The load line creates the type Plugin of the global namespace.")]
public sealed class Plugin : PluginBase
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="Plugin"/> class for the LiveSplit script that creates it.
    /// </summary>
    public Plugin()
        : this(new LiveSplitScriptHost())
    {
    }

    /// <summary>
    ///     Initializes a new instance of the <see cref="Plugin"/> class.
    /// </summary>
    /// <param name="scriptHost">The script runtime the plugin runs in.</param>
    internal Plugin(IScriptHost scriptHost)
        : base(scriptHost)
    {
    }
}
