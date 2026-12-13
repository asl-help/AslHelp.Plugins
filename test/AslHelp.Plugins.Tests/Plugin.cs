using AslHelp;
using AslHelp.Engines;
using AslHelp.Memory;
using AslHelp.Memory.Remote;
using AslHelp.Memory.Watching;
using AslHelp.Plugins;
using AslHelp.Plugins.Tests.Sample;
using System.Diagnostics.CodeAnalysis;

/// <summary>
///     Provides the plugin of the LiveSplit tests, which a script creates with the load line of an engine plugin.
/// </summary>
/// <remarks>
///     Only uses the public members of the base, so it builds the way an engine plugin outside the repo does.
/// </remarks>
[SuppressMessage("Design", "CA1050:Declare types in namespaces", Justification = "The load line creates the type Plugin of the global namespace.")]
public sealed class Plugin : PluginBase
{
    private readonly AttachedEngine<IWatcherSource> _magic;
    private readonly AttachedEngine<SampleSurface> _sample;

    /// <summary>
    ///     Initializes a new instance of the <see cref="Plugin"/> class.
    /// </summary>
    public Plugin()
    {
        _magic = new(this, new MagicEngine());
        _sample = new(this, new SampleEngine());
    }

    /// <summary>
    ///     Gets the source of a watcher for the 1st 2 bytes of the main module of the game, which are <c>MZ</c>.
    /// </summary>
    public IWatcherSource Magic => _magic.Surface;

    /// <summary>
    ///     Gets the surface of the made-up engine of the tests, which gives member chains like an engine plugin.
    /// </summary>
    public SampleSurface Sample => _sample.Surface;
}

file sealed class MagicEngine : IEngine<IWatcherSource>
{
    public Result<IWatcherSource> Attach(RemoteProcessMemory memory, MemoryModule mainModule)
    {
        return new MagicSource(memory, mainModule.Range.Start);
    }
}

file sealed class MagicSource(
    RemoteProcessMemory memory,
    Address imageBase) : IWatcherSource
{
    public Watcher CreateWatcher(ITickCounter ticks)
    {
        return new MemoryWatcher<ushort>(ticks, memory, new PointerPath(imageBase));
    }
}
