using AslHelp;
using AslHelp.Engines;
using AslHelp.Memory;
using AslHelp.Memory.Remote;
using AslHelp.Memory.Watching;
using AslHelp.Plugins;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

/// <summary>
///     Provides the plugin of the LiveSplit tests, which a script creates with the load line of an engine plugin.
/// </summary>
[SuppressMessage("Design", "CA1050:Declare types in namespaces", Justification = "The load line creates the type Plugin of the global namespace.")]
public sealed class Plugin : PluginBase
{
    private readonly AttachedEngine<IWatcherSource> _magic;

    /// <summary>
    ///     Initializes a new instance of the <see cref="Plugin"/> class.
    /// </summary>
    public Plugin()
    {
        _magic = new(this, new MagicEngine());
    }

    /// <summary>
    ///     Gets the source of a watcher for the 1st 2 bytes of the main module of the game, which are <c>MZ</c>.
    /// </summary>
    public IWatcherSource Magic => _magic.Surface;
}

file sealed class MagicEngine : IEngine<IWatcherSource>
{
    public Result<IWatcherSource> Attach(Process game, RemoteProcessMemory memory)
    {
        return new MagicSource(memory, new Address((ulong)game.MainModule.BaseAddress));
    }
}

file sealed class MagicSource(
    RemoteProcessMemory memory,
    Address imageBase) : IWatcherSource
{
    public Watcher CreateWatcher(ITickCounter ticks)
    {
        return new MemoryWatcher<ushort>(ticks, memory, imageBase);
    }
}
