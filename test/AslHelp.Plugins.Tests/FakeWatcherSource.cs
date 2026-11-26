using AslHelp.Engines;
using AslHelp.Memory.Watching;
using System.Collections.Generic;

namespace AslHelp.Plugins.Tests;

/// <summary>
///     Provides watchers that read a value a test sets by hand.
/// </summary>
/// <typeparam name="T">The type of the value.</typeparam>
/// <param name="value">The value every created watcher reads.</param>
internal sealed class FakeWatcherSource<T>(T? value) : IWatcherSource
{
    /// <summary>
    ///     Gets the created watchers.
    /// </summary>
    public List<FakeWatcher<T>> Created { get; } = [];

    /// <inheritdoc/>
    public Watcher CreateWatcher(ITickCounter ticks)
    {
        FakeWatcher<T> watcher = new(ticks) { Value = value };
        Created.Add(watcher);

        return watcher;
    }
}
