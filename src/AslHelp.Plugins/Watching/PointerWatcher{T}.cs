using AslHelp.Memory;
using AslHelp.Memory.Watching;
using System;
using System.Collections.Generic;
using DeepPointer = LiveSplit.ComponentUtil.DeepPointer;

namespace AslHelp.Plugins.Watching;

/// <summary>
///     Represents a watcher of a value at the end of a LiveSplit <see cref="DeepPointer"/>, which the watcher resolves on each read.
/// </summary>
/// <typeparam name="T">The type of the value, like an <see langword="int"/>, an array or a <see langword="string"/>.</typeparam>
/// <param name="ticks">The tick counter that limits the watcher to 1 read per tick.</param>
/// <param name="memory">The memory of the game process, which resolves the pointer path.</param>
/// <param name="deepPointer">The pointer path.</param>
/// <param name="read">The read of the value at the end of the path.</param>
/// <param name="comparer">The comparer for 2 reads or <see langword="null"/> for the default comparer of <typeparamref name="T"/>.</param>
internal sealed class PointerWatcher<T>(
    ITickCounter ticks,
    PluginMemory memory,
    DeepPointer deepPointer,
    Func<Address, Result<T>> read,
    IEqualityComparer<T?>? comparer = null) : Watcher<T>(ticks, comparer)
{
    /// <summary>
    ///     Formats the watcher as the type it reads.
    /// </summary>
    /// <returns>
    ///     The formatted watcher, like <c>Int32 at a DeepPointer</c>.
    /// </returns>
    public override string ToString()
    {
        return SR.FormatPointerWatcherText(typeof(T).Name);
    }

    /// <inheritdoc/>
    protected override Result<T> Read()
    {
        return memory.Resolve(deepPointer).TryUnwrap(out var address, out var error) ? read(address) : error;
    }
}
