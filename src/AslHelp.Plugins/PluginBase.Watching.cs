using AslHelp.Engines;
using AslHelp.Memory;
using AslHelp.Memory.Watching;
using AslHelp.Plugins.Members;
using AslHelp.Plugins.Watching;
using System;
using System.Collections.Generic;
using DeepPointer = LiveSplit.ComponentUtil.DeepPointer;
using ReadStringType = LiveSplit.ComponentUtil.ReadStringType;

namespace AslHelp.Plugins;

public abstract partial class PluginBase
{
    /// <summary>
    ///     Creates a watcher of a value at the end of a pointer path.
    /// </summary>
    /// <remarks>
    ///     The watcher is a LiveSplit <c>MemoryWatcher&lt;T&gt;</c>. Put it in <c>Watchers["name"]</c> or in a
    ///     <c>MemoryWatcherList</c> of the script. It resolves the pointer path on each read, like LiveSplit does.
    /// </remarks>
    /// <typeparam name="T">The type of the value, like <see langword="int"/> or <see langword="float"/>.</typeparam>
    /// <param name="deepPointer">The pointer path, like <c>new DeepPointer("game.dll", 0x1234, 0x10)</c>.</param>
    /// <returns>
    ///     The watcher.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="deepPointer"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>,
    ///     <see cref="Initialize()"/> didn't run yet, <see cref="Shutdown"/> already ran or LiveSplit isn't connected to a game.
    /// </exception>
    public PluginWatcher<T> Watch<T>(DeepPointer deepPointer)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(deepPointer);
        ThrowIfPointer<T>();

        var memory = Memory;

        PointerWatcher<T> watcher = new(_ticks, memory, deepPointer, address => memory.Remote.Read<T>(address));

        return new(_ticks, watcher, _log!);
    }

    /// <summary>
    ///     Creates a watcher of a value at an address.
    /// </summary>
    /// <remarks>
    ///     The watcher is a LiveSplit <c>MemoryWatcher&lt;T&gt;</c>.
    /// </remarks>
    /// <typeparam name="T">The type of the value, like <see langword="int"/> or <see langword="float"/>.</typeparam>
    /// <param name="address">The address.</param>
    /// <returns>
    ///     The watcher.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>,
    ///     <see cref="Initialize()"/> didn't run yet, <see cref="Shutdown"/> already ran or LiveSplit isn't connected to a game.
    /// </exception>
    public PluginWatcher<T> Watch<T>(IntPtr address)
        where T : unmanaged
    {
        ThrowIfPointer<T>();

        return new(_ticks, new MemoryWatcher<T>(_ticks, Memory.Remote, (Address)address), _log!);
    }

    /// <summary>
    ///     Creates a watcher of any watcher source, like a chain of an engine.
    /// </summary>
    /// <remarks>
    ///     The watcher is a LiveSplit <c>MemoryWatcher</c>, the same as <c>Watchers["name"] = source</c> creates. Use it for a
    ///     <c>MemoryWatcherList</c> of the script. A struct value gets its members by name and an object address is an
    ///     <see cref="IntPtr"/>.
    /// </remarks>
    /// <param name="source">The watcher source.</param>
    /// <returns>
    ///     The watcher.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="source"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet or <see cref="Shutdown"/> already ran.
    /// </exception>
    public PluginWatcher Watch(IWatcherSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        ThrowIfNotReady();

        return new(_ticks, source.CreateWatcher(_ticks), _log!);
    }

    /// <summary>
    ///     Creates a watcher of consecutive values at the end of a pointer path.
    /// </summary>
    /// <remarks>
    ///     The watcher compares the values 1 by 1, so <c>Changed</c> is <see langword="true"/> when any value changed and an unchanged
    ///     array keeps its object. <c>Current</c> is an array of <typeparamref name="T"/>.
    /// </remarks>
    /// <typeparam name="T">The type of a value, like <see langword="int"/> or <see langword="float"/>.</typeparam>
    /// <param name="deepPointer">The pointer path.</param>
    /// <param name="length">The number of values.</param>
    /// <returns>
    ///     The watcher.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="deepPointer"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="length"/> is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>,
    ///     <see cref="Initialize()"/> didn't run yet, <see cref="Shutdown"/> already ran or LiveSplit isn't connected to a game.
    /// </exception>
    public PluginWatcher WatchArray<T>(DeepPointer deepPointer, int length)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(deepPointer);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ThrowIfPointer<T>();

        var memory = Memory;
        PointerWatcher<T[]> watcher = new(
            _ticks,
            memory,
            deepPointer,
            address => memory.Remote.ReadArray<T>(address, length),
            ContentsComparer<T>.Instance);

        return new(_ticks, watcher, _log!);
    }

    /// <summary>
    ///     Creates a watcher of consecutive values at an address.
    /// </summary>
    /// <remarks>
    ///     The watcher compares the values like <see cref="WatchArray{T}(DeepPointer, int)"/>.
    /// </remarks>
    /// <typeparam name="T">The type of a value, like <see langword="int"/> or <see langword="float"/>.</typeparam>
    /// <param name="address">The address.</param>
    /// <param name="length">The number of values.</param>
    /// <returns>
    ///     The watcher.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="length"/> is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>,
    ///     <see cref="Initialize()"/> didn't run yet, <see cref="Shutdown"/> already ran or LiveSplit isn't connected to a game.
    /// </exception>
    public PluginWatcher WatchArray<T>(IntPtr address, int length)
        where T : unmanaged
    {
        ThrowIfPointer<T>();

        return new(_ticks, new ArrayWatcher<T>(_ticks, Memory.Remote, length, (Address)address), _log!);
    }

    /// <summary>
    ///     Creates a watcher of a string at the end of a pointer path.
    /// </summary>
    /// <remarks>
    ///     The watcher is a LiveSplit <c>StringWatcher</c> and takes its parameters in the same order.
    /// </remarks>
    /// <param name="deepPointer">The pointer path.</param>
    /// <param name="type">The encoding of the string.</param>
    /// <param name="length">
    ///     The number of units of the encoding to read, bytes for ASCII and UTF8 and chars for UTF16. AutoDetect counts in the unit of
    ///     the encoding it picks. The string ends at the 1st 0 in them.
    /// </param>
    /// <returns>
    ///     The watcher.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="deepPointer"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="type"/> isn't a value of <see cref="ReadStringType"/> or <paramref name="length"/> is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet, <see cref="Shutdown"/> already ran or LiveSplit isn't connected to a game.
    /// </exception>
    public PluginStringWatcher WatchString(DeepPointer deepPointer, ReadStringType type, int length)
    {
        ArgumentNullException.ThrowIfNull(deepPointer);
        var stringType = PluginMemory.ToStringType(type);
        ArgumentOutOfRangeException.ThrowIfNegative(length);

        var memory = Memory;

        PointerWatcher<string> watcher = new(_ticks, memory, deepPointer, address => memory.Remote.ReadString(address, length, stringType));

        return new(_ticks, watcher, _log!);
    }

    /// <summary>
    ///     Creates a watcher of a string at an address.
    /// </summary>
    /// <remarks>
    ///     The watcher is a LiveSplit <c>StringWatcher</c> and takes its parameters in the same order.
    /// </remarks>
    /// <param name="address">The address.</param>
    /// <param name="type">The encoding of the string.</param>
    /// <param name="length">
    ///     The number of units of the encoding to read, bytes for ASCII and UTF8 and chars for UTF16. AutoDetect counts in the unit of
    ///     the encoding it picks. The string ends at the 1st 0 in them.
    /// </param>
    /// <returns>
    ///     The watcher.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="type"/> isn't a value of <see cref="ReadStringType"/> or <paramref name="length"/> is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet, <see cref="Shutdown"/> already ran or LiveSplit isn't connected to a game.
    /// </exception>
    public PluginStringWatcher WatchString(IntPtr address, ReadStringType type, int length)
    {
        var stringType = PluginMemory.ToStringType(type);

        return new(_ticks, new StringWatcher(_ticks, Memory.Remote, length, stringType, (Address)address), _log!);
    }

    /// <summary>
    ///     Reads the value at the end of a chain once, without a watcher.
    /// </summary>
    /// <remarks>
    ///     Reads every step again, so use it for a value a script needs once, like in <c>init {}</c>.
    ///     A struct value gets its members by name and an object address is an <see cref="IntPtr"/>.
    /// </remarks>
    /// <param name="chain">The chain, like <c>vars.Helper.Unreal.GetGWorld().GameState.Level</c>.</param>
    /// <returns>
    ///     The value.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="chain"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet, <see cref="Shutdown"/> already ran or the chain doesn't read.
    /// </exception>
    public object? Read(MemberChain chain)
    {
        ArgumentNullException.ThrowIfNull(chain);
        ThrowIfNotReady();

        return ScriptValue.From(Unwrap(chain.Read()));
    }

    /// <summary>
    ///     Reads the value of type <typeparamref name="T"/> at the end of a chain once, without a watcher.
    /// </summary>
    /// <remarks>
    ///     Reads like <see cref="Read(MemberChain)"/>.
    /// </remarks>
    /// <typeparam name="T">The type of the value, like <see langword="int"/>.</typeparam>
    /// <param name="chain">The chain.</param>
    /// <returns>
    ///     The value.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="chain"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet, <see cref="Shutdown"/> already ran, the chain doesn't read or its value isn't a
    ///     <typeparamref name="T"/>.
    /// </exception>
    public T Read<T>(MemberChain chain)
    {
        ArgumentNullException.ThrowIfNull(chain);
        ThrowIfNotReady();

        return Unwrap(chain.Read<T>());
    }

    // Throw at once, because the size of a pointer depends on the game. An IntPtr would stay at 0 without a log line and an Address
    // turns into the IntPtr of a script, which the typed Current can't cast back.
    private static void ThrowIfPointer<T>()
    {
        if (typeof(T) == typeof(IntPtr) || typeof(T) == typeof(UIntPtr) || typeof(T) == typeof(Address))
        {
            throw new InvalidOperationException(SR.FormatWatchPointerType(typeof(T).Name));
        }
    }
}

/// <summary>
///     Compares 2 arrays element by element, like <c>ArrayWatcher&lt;T&gt;</c> of AslHelp.Memory.
/// </summary>
/// <remarks>
///     Every read creates a new array, so the default comparer would report a change on every read.
///     The comparer of <c>ArrayWatcher&lt;T&gt;</c> in AslHelp.Memory isn't public.
/// </remarks>
/// <typeparam name="T">The type of an element.</typeparam>
file sealed class ContentsComparer<T> : IEqualityComparer<T[]?>
    where T : unmanaged
{
    /// <summary>
    ///     Gets the comparer.
    /// </summary>
    public static ContentsComparer<T> Instance { get; } = new();

    /// <inheritdoc/>
    public bool Equals(T[]? x, T[]? y)
    {
        if (x is null || y is null || x.Length != y.Length)
        {
            return ReferenceEquals(x, y);
        }

        var comparer = EqualityComparer<T>.Default;
        for (int i = 0; i < x.Length; i++)
        {
            if (!comparer.Equals(x[i], y[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc/>
    public int GetHashCode(T[]? obj)
    {
        return obj?.Length ?? 0;
    }
}
