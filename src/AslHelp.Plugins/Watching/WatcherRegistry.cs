using AslHelp.Engines;
using AslHelp.Memory.Watching;
using AslHelp.Plugins.Logging;
using System;
using System.Collections.Generic;

namespace AslHelp.Plugins.Watching;

/// <summary>
///     Represents the watchers of a script by name.
/// </summary>
/// <remarks>
///     The keys compare ordinally. The plugin clears the watchers when the game process goes away or changes.
/// </remarks>
public sealed class WatcherRegistry
{
    private readonly Dictionary<string, WatcherCheck> _checks = [with(StringComparer.Ordinal)];
    private readonly ITickCounter _ticks;
    private readonly Dictionary<string, WatcherValue> _values = [with(StringComparer.Ordinal)];

    /// <summary>
    ///     Initializes a new instance of the <see cref="WatcherRegistry"/> class.
    /// </summary>
    /// <param name="ticks">The tick counter that a watcher source gets for its watcher.</param>
    internal WatcherRegistry(ITickCounter ticks)
    {
        _ticks = ticks;
    }

    /// <summary>
    ///     Gets or sets the watcher called <paramref name="name"/>.
    /// </summary>
    /// <remarks>
    ///     Setting takes a <see cref="Watcher"/> as it is and creates the watcher of an <see cref="IWatcherSource"/>
    ///     with the ticks of the plugin. Setting a name again replaces its watcher.
    ///     <see cref="PluginBase.Update"/> checks the latest read of the watcher of a source and logs why it failed, once per reason.
    /// </remarks>
    /// <param name="name">The name, which is also the member of <c>current</c> that <see cref="MapTo"/> writes.</param>
    /// <returns>
    ///     The watcher.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     The value is neither a <see cref="Watcher"/> nor an <see cref="IWatcherSource"/>.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="name"/> or the value is <see langword="null"/>.
    /// </exception>
    /// <exception cref="KeyNotFoundException">
    ///     <paramref name="name"/> isn't registered on a get.
    /// </exception>
    public object this[string name]
    {
        get
        {
            ArgumentNullException.ThrowIfNull(name);

            if (!_values.TryGetValue(name, out var value))
            {
                throw new KeyNotFoundException(SR.FormatWatcherNotFound(name));
            }

            return value.Watcher;
        }
        set
        {
            ArgumentNullException.ThrowIfNull(name);
            ArgumentNullException.ThrowIfNull(value);

            var watcher = value switch
            {
                Watcher given => given,
                IWatcherSource source => source.CreateWatcher(_ticks),
                _ => throw new ArgumentException(SR.FormatWatcherValueInvalid(value.GetType().Name), nameof(value)),
            };

            _values[name] = WatcherValue.Create(watcher);

            if (value is IWatcherSource)
            {
                _checks[name] = new WatcherCheck(name, watcher);
            }
            else
            {
                _ = _checks.Remove(name);
            }
        }
    }

    /// <summary>
    ///     Writes the current value of every watcher into <paramref name="current"/> under its name.
    /// </summary>
    /// <remarks>
    ///     Pass the <c>current</c> of the script. An unchanged value keeps its box, so the steady state doesn't allocate.
    ///     A watcher that throws stops the call. The watchers after it keep the values of the last call.
    /// </remarks>
    /// <param name="current">The members to write.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="current"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     A watcher with <see cref="FailAction.Throw"/> failed to read.
    /// </exception>
    public void MapTo(IDictionary<string, object?> current)
    {
        ArgumentNullException.ThrowIfNull(current);

        foreach (var pair in _values)
        {
            current[pair.Key] = pair.Value.Current;
        }
    }

    /// <summary>
    ///     Checks the watcher of every source and logs why it fails.
    /// </summary>
    /// <param name="log">The log of the plugin.</param>
    internal void Check(PluginLog log)
    {
        foreach (var check in _checks.Values)
        {
            check.Check(log);
        }
    }

    /// <summary>
    ///     Removes every watcher.
    /// </summary>
    internal void Clear()
    {
        _checks.Clear();
        _values.Clear();
    }
}
