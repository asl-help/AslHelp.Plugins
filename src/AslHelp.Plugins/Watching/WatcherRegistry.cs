using AslHelp.Engines;
using AslHelp.Plugins.Logging;
using LiveSplit.ComponentUtil;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.ExceptionServices;

namespace AslHelp.Plugins.Watching;

/// <summary>
///     Represents the watchers of a script by name, in the order the script registered them.
/// </summary>
/// <remarks>
///     <see cref="PluginBase.Update"/> updates every watcher in 1 round, so chains that share the start of their path read it once.
///     The names compare ordinally. The plugin clears the watchers when the game process exits or changes.
/// </remarks>
[SuppressMessage(
    "Naming",
    "CA1710:Identifiers should have correct suffix",
    Justification = "A registry of watchers by name, which a script reaches as Watchers and never by its type name.")]
public sealed class WatcherRegistry : IReadOnlyCollection<MemoryWatcher>
{
    private readonly Dictionary<string, int> _indexes = [with(StringComparer.Ordinal)];
    private readonly PluginLog _log;

    // Keep the names apart from the watchers, because a script can set Name of a watcher after it registered it.
    private readonly List<string> _names = [];
    private readonly TickCounter _ticks;
    private readonly List<MemoryWatcher> _watchers = [];

    /// <summary>
    ///     Initializes a new instance of the <see cref="WatcherRegistry"/> class.
    /// </summary>
    /// <param name="ticks">The ticks of the plugin, which a watcher source gets for its watcher.</param>
    /// <param name="log">The log of the plugin.</param>
    internal WatcherRegistry(TickCounter ticks, PluginLog log)
    {
        _ticks = ticks;
        _log = log;
    }

    /// <summary>
    ///     Gets the number of watchers.
    /// </summary>
    public int Count => _watchers.Count;

    /// <summary>
    ///     Gets or sets the watcher called <paramref name="name"/>.
    /// </summary>
    /// <remarks>
    ///     Setting takes a LiveSplit <see cref="MemoryWatcher"/> as it is and creates a <see cref="PluginWatcher"/> for an
    ///     <see cref="IWatcherSource"/>, like a chain. It sets the <c>Name</c> of the watcher. Setting a name again replaces its
    ///     watcher in the same place.
    /// </remarks>
    /// <param name="name">The name, which is also the member of <c>current</c> that <see cref="MapTo"/> writes.</param>
    /// <returns>
    ///     The LiveSplit watcher.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     The value is neither a <see cref="MemoryWatcher"/> nor an <see cref="IWatcherSource"/>.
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

            return _indexes.TryGetValue(name, out int index)
                ? _watchers[index]
                : throw new KeyNotFoundException(SR.FormatWatcherNotFound(name));
        }
        set
        {
            ArgumentNullException.ThrowIfNull(name);
            ArgumentNullException.ThrowIfNull(value);

            var watcher = value switch
            {
                MemoryWatcher given => given,
                IWatcherSource source => new PluginWatcher(_ticks, source.CreateWatcher(_ticks), _log),
                _ => throw new ArgumentException(SR.FormatWatcherValueInvalid(value.GetType().Name), nameof(value)),
            };

            watcher.Name = name;

            if (_indexes.TryGetValue(name, out int index))
            {
                _watchers[index] = watcher;
                return;
            }

            _indexes.Add(name, _watchers.Count);
            _names.Add(name);
            _watchers.Add(watcher);
        }
    }

    /// <summary>
    ///     Returns an enumerator of the watchers, in the order the script registered them.
    /// </summary>
    /// <returns>
    ///     The enumerator.
    /// </returns>
    public List<MemoryWatcher>.Enumerator GetEnumerator()
    {
        return _watchers.GetEnumerator();
    }

    /// <summary>
    ///     Writes the current value of every watcher into <paramref name="current"/> under its name.
    /// </summary>
    /// <remarks>
    ///     Pass the <c>current</c> of the script after the update. The call doesn't read, so an unchanged value keeps its object.
    /// </remarks>
    /// <param name="current">The members to write.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="current"/> is <see langword="null"/>.
    /// </exception>
    public void MapTo(IDictionary<string, object?> current)
    {
        ArgumentNullException.ThrowIfNull(current);

        for (int i = 0; i < _watchers.Count; i++)
        {
            current[_names[i]] = _watchers[i].Current;
        }
    }

    /// <summary>
    ///     Resets every watcher, so the next update fills it and isn't a change.
    /// </summary>
    public void ResetAll()
    {
        foreach (var watcher in _watchers)
        {
            watcher.Reset();
        }
    }

    /// <inheritdoc/>
    IEnumerator<MemoryWatcher> IEnumerable<MemoryWatcher>.GetEnumerator()
    {
        return GetEnumerator();
    }

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    /// <summary>
    ///     Removes every watcher.
    /// </summary>
    internal void Clear()
    {
        _indexes.Clear();
        _names.Clear();
        _watchers.Clear();
    }

    /// <summary>
    ///     Updates every watcher once, in the order the script registered them.
    /// </summary>
    /// <remarks>
    ///     Only the round of <see cref="PluginBase.Update"/> calls it, because a 2nd update of a LiveSplit watcher in 1 tick reads
    ///     again and loses its <c>Changed</c>. A watcher that throws doesn't stop the watchers after it, so the values of a script
    ///     are all of 1 tick. The call throws the 1st exception again once every watcher updated.
    /// </remarks>
    /// <param name="game">The game process, which a LiveSplit watcher reads.</param>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The 1st exception is thrown again once every watcher updated.")]
    internal void UpdateAll(Process game)
    {
        ExceptionDispatchInfo? first = null;

        foreach (var watcher in _watchers)
        {
            try
            {
                _ = watcher.Update(game);
            }
            catch (Exception ex)
            {
                first ??= ExceptionDispatchInfo.Capture(ex);
            }
        }

        first?.Throw();
    }
}
