using AslHelp.Memory.Remote;
using System;
using System.Diagnostics.CodeAnalysis;

namespace AslHelp.Plugins;

/// <summary>
///     Provides the surface of an engine and attaches it once per game process of a plugin.
/// </summary>
/// <remarks>
///     An engine plugin creates 1 instance in its constructor and returns <see cref="Surface"/> from its engine property.
/// </remarks>
/// <typeparam name="TSurface">The type of the surface.</typeparam>
public sealed class AttachedEngine<TSurface>
    where TSurface : class
{
    private readonly IEngine<TSurface> _engine;
    private readonly PluginBase _plugin;

    private RemoteProcessMemory? _memory;

    /// <summary>
    ///     Initializes a new instance of the <see cref="AttachedEngine{TSurface}"/> class.
    /// </summary>
    /// <param name="plugin">The plugin whose game process the engine attaches to.</param>
    /// <param name="engine">The engine.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="plugin"/> or <paramref name="engine"/> is <see langword="null"/>.
    /// </exception>
    public AttachedEngine(PluginBase plugin, IEngine<TSurface> engine)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        ArgumentNullException.ThrowIfNull(engine);

        _plugin = plugin;
        _engine = engine;
    }

    /// <summary>
    ///     Gets the surface of the engine for the current game process.
    /// </summary>
    /// <remarks>
    ///     Attaches on the 1st use and returns the same surface until the game process changes.
    ///     A failed attach throws and the next use tries again, so <c>init {}</c> runs again until the game is ready.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    ///     The plugin isn't initialized or is shut down, LiveSplit isn't connected to a game, the game process doesn't open or
    ///     the attach fails.
    /// </exception>
    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "PluginBase disposes the memory.")]
    public TSurface Surface
    {
        get
        {
            if (!_plugin.Connect(out var game).TryUnwrap(out var memory, out var error))
            {
                throw new InvalidOperationException(error.Message);
            }

            if (ReferenceEquals(memory, _memory))
            {
                return field!;
            }

            if (!_engine.Attach(game!, memory).TryUnwrap(out var surface, out error))
            {
                throw new InvalidOperationException(error.Message);
            }

            _memory = memory;
            field = surface;

            return surface;
        }
    }
}
