using AslHelp.Plugins.Errors;
using System;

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
    // Try a failed attach again 64 uses later, so a game that doesn't fit doesn't get its executable scanned on every init {}.
    private const int RetryInterval = 64;

    private readonly IEngine<TSurface> _engine;
    private readonly PluginBase _plugin;

    private ResultError? _error;
    private PluginMemory? _memory;
    private int _skips;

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
    ///     A failed attach throws, so <c>init {}</c> runs again until the game is ready. An attach that failed with an
    ///     <see cref="AttachNotReadyError"/> tries again on the next use. After any other failure the plugin tries again 64 uses later
    ///     and throws the same message until then. A new game process tries at once.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    ///     The plugin isn't initialized or is shut down, LiveSplit isn't connected to a game, the game process doesn't open,
    ///     Windows didn't list its modules or the attach fails.
    /// </exception>
    public TSurface Surface
    {
        get
        {
            if (!_plugin.Connect().TryUnwrap(out var memory, out var error))
            {
                throw new InvalidOperationException(error.Message);
            }

            if (ReferenceEquals(memory, _memory))
            {
                if (_error is null)
                {
                    return field!;
                }

                if (_skips > 0)
                {
                    _skips--;
                    throw new InvalidOperationException(_error.Message);
                }
            }

            var attach = _engine.Attach(memory.Remote, memory.MainModule.Module);

            // Keep the memory only once the engine returned, so an engine that throws gets called again on the next use.
            _memory = memory;

            if (!attach.TryUnwrap(out var surface, out error))
            {
                _error = error;
                _skips = error is AttachNotReadyError ? 0 : RetryInterval - 1;
                throw new InvalidOperationException(error.Message);
            }

            _error = null;
            field = surface;

            return surface;
        }
    }
}
