using AslHelp.Engines;
using AslHelp.Memory;
using AslHelp.Memory.Watching;
using AslHelp.Plugins.Members;
using AslHelp.Plugins.Watching;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using ReadStringType = LiveSplit.ComponentUtil.ReadStringType;

namespace AslHelp.Plugins;

public abstract partial class PluginBase
{
    /// <summary>
    ///     Creates a watcher of a value at the end of a pointer path that starts in the main module.
    /// </summary>
    /// <remarks>
    ///     The watcher is a LiveSplit <c>MemoryWatcher&lt;T&gt;</c>. Put it in <c>Watchers["name"]</c> or in a
    ///     <c>MemoryWatcherList</c> of the script. It follows the path on each read, like a LiveSplit <c>DeepPointer</c>: it reads
    ///     the pointer at the start and adds the next offset, once per offset.
    /// </remarks>
    /// <typeparam name="T">The type of the value, like <see langword="int"/> or <see langword="float"/>.</typeparam>
    /// <param name="baseOffset">The offset of the start from the base of the main module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <returns>
    ///     The watcher.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>,
    ///     <see cref="Initialize()"/> didn't run yet, <see cref="Shutdown"/> already ran or LiveSplit isn't connected to a game.
    /// </exception>
    public PluginWatcher<T> Watch<T>(long baseOffset, params int[] offsets)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(offsets);
        PluginMemory.ThrowIfPointer<T>();

        return Watch<T>(Memory.MainModule, baseOffset, offsets);
    }

    /// <inheritdoc cref="Watch{T}(long, int[])"/>
    /// <summary>
    ///     Creates a watcher of a value at the end of a pointer path that starts in a module.
    /// </summary>
    /// <remarks>
    ///     The watcher finds the module once, so a module that isn't loaded yet fails in the line that creates the watcher.
    /// </remarks>
    /// <param name="module">The file name of the module, like <c>game.dll</c>, which matches ignoring case.</param>
    /// <param name="baseOffset">The offset of the start from the base of the module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>,
    ///     <see cref="Initialize()"/> didn't run yet, <see cref="Shutdown"/> already ran, LiveSplit isn't connected to a game or the
    ///     module isn't loaded.
    /// </exception>
    public PluginWatcher<T> Watch<T>(string module, long baseOffset, params int[] offsets)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(offsets);
        PluginMemory.ThrowIfPointer<T>();

        return Watch<T>(Memory.Modules[module], baseOffset, offsets);
    }

    /// <inheritdoc cref="Watch{T}(long, int[])"/>
    /// <summary>
    ///     Creates a watcher of a value at the end of a pointer path that starts in a module.
    /// </summary>
    /// <param name="module">The module, like <c>Memory.MainModule</c>.</param>
    /// <param name="baseOffset">The offset of the start from the base of the module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    public PluginWatcher<T> Watch<T>(PluginModule module, long baseOffset, params int[] offsets)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(offsets);
        PluginMemory.ThrowIfPointer<T>();

        return Watch<T>(PluginMemory.Start(module, baseOffset), offsets);
    }

    /// <inheritdoc cref="Watch{T}(long, int[])"/>
    /// <summary>
    ///     Creates a watcher of a value at the end of a pointer path that starts at an address.
    /// </summary>
    /// <param name="address">The address of the start.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    public PluginWatcher<T> Watch<T>(IntPtr address, params int[] offsets)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(offsets);
        PluginMemory.ThrowIfPointer<T>();

        var path = new PointerPath((Address)address, PluginMemory.Widen(offsets));

        return new(_ticks, new MemoryWatcher<T>(_ticks, Memory.Remote, path), _log!);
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
    ///     Creates a watcher of consecutive values at the end of a pointer path that starts in the main module.
    /// </summary>
    /// <remarks>
    ///     The path works like the path of <see cref="Watch{T}(long, int[])"/>. The watcher compares the values 1 by 1, so
    ///     <c>Changed</c> is <see langword="true"/> when any value changed and an unchanged array keeps its object. <c>Current</c> is
    ///     an array of <typeparamref name="T"/>.
    /// </remarks>
    /// <typeparam name="T">The type of a value, like <see langword="int"/> or <see langword="float"/>.</typeparam>
    /// <param name="length">The number of values.</param>
    /// <param name="baseOffset">The offset of the start from the base of the main module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <returns>
    ///     The watcher.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="length"/> is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>,
    ///     <see cref="Initialize()"/> didn't run yet, <see cref="Shutdown"/> already ran or LiveSplit isn't connected to a game.
    /// </exception>
    public PluginWatcher WatchArray<T>(int length, long baseOffset, params int[] offsets)
        where T : unmanaged
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentNullException.ThrowIfNull(offsets);
        PluginMemory.ThrowIfPointer<T>();

        return WatchArray<T>(length, Memory.MainModule, baseOffset, offsets);
    }

    /// <inheritdoc cref="WatchArray{T}(int, long, int[])"/>
    /// <summary>
    ///     Creates a watcher of consecutive values at the end of a pointer path that starts in a module.
    /// </summary>
    /// <param name="length">The number of values.</param>
    /// <param name="module">The file name of the module, like <c>game.dll</c>, which matches ignoring case.</param>
    /// <param name="baseOffset">The offset of the start from the base of the module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>,
    ///     <see cref="Initialize()"/> didn't run yet, <see cref="Shutdown"/> already ran, LiveSplit isn't connected to a game or the
    ///     module isn't loaded.
    /// </exception>
    public PluginWatcher WatchArray<T>(int length, string module, long baseOffset, params int[] offsets)
        where T : unmanaged
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentNullException.ThrowIfNull(offsets);
        PluginMemory.ThrowIfPointer<T>();

        return WatchArray<T>(length, Memory.Modules[module], baseOffset, offsets);
    }

    /// <inheritdoc cref="WatchArray{T}(int, long, int[])"/>
    /// <summary>
    ///     Creates a watcher of consecutive values at the end of a pointer path that starts in a module.
    /// </summary>
    /// <param name="length">The number of values.</param>
    /// <param name="module">The module, like <c>Memory.MainModule</c>.</param>
    /// <param name="baseOffset">The offset of the start from the base of the module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    public PluginWatcher WatchArray<T>(int length, PluginModule module, long baseOffset, params int[] offsets)
        where T : unmanaged
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentNullException.ThrowIfNull(offsets);
        PluginMemory.ThrowIfPointer<T>();

        return WatchArray<T>(length, PluginMemory.Start(module, baseOffset), offsets);
    }

    /// <inheritdoc cref="WatchArray{T}(int, long, int[])"/>
    /// <summary>
    ///     Creates a watcher of consecutive values at the end of a pointer path that starts at an address.
    /// </summary>
    /// <param name="length">The number of values.</param>
    /// <param name="address">The address of the start.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    public PluginWatcher WatchArray<T>(int length, IntPtr address, params int[] offsets)
        where T : unmanaged
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentNullException.ThrowIfNull(offsets);
        PluginMemory.ThrowIfPointer<T>();

        var path = new PointerPath((Address)address, PluginMemory.Widen(offsets));

        return new(_ticks, new ArrayWatcher<T>(_ticks, Memory.Remote, path, length), _log!);
    }

    /// <summary>
    ///     Creates a watcher of a string at the end of a pointer path that starts in the main module.
    /// </summary>
    /// <remarks>
    ///     The path works like the path of <see cref="Watch{T}(long, int[])"/>. The watcher is a LiveSplit <c>StringWatcher</c>.
    /// </remarks>
    /// <param name="length">
    ///     The number of units of the encoding to read, bytes for ASCII and UTF8 and chars for UTF16. AutoDetect counts in the unit of
    ///     the encoding it picks. The string ends at the 1st 0 in them.
    /// </param>
    /// <param name="type">The encoding of the string.</param>
    /// <param name="baseOffset">The offset of the start from the base of the main module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <returns>
    ///     The watcher.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="type"/> isn't a value of <see cref="ReadStringType"/> or <paramref name="length"/> is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet, <see cref="Shutdown"/> already ran or LiveSplit isn't connected to a game.
    /// </exception>
    public PluginStringWatcher WatchString(int length, ReadStringType type, long baseOffset, params int[] offsets)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        _ = PluginMemory.ToStringType(type);
        ArgumentNullException.ThrowIfNull(offsets);

        return WatchString(length, type, Memory.MainModule, baseOffset, offsets);
    }

    /// <inheritdoc cref="WatchString(int, ReadStringType, long, int[])"/>
    /// <summary>
    ///     Creates a watcher of a string at the end of a pointer path that starts in a module.
    /// </summary>
    /// <param name="length">
    ///     The number of units of the encoding to read, bytes for ASCII and UTF8 and chars for UTF16. AutoDetect counts in the unit of
    ///     the encoding it picks. The string ends at the 1st 0 in them.
    /// </param>
    /// <param name="type">The encoding of the string.</param>
    /// <param name="module">The file name of the module, like <c>game.dll</c>, which matches ignoring case.</param>
    /// <param name="baseOffset">The offset of the start from the base of the module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet, <see cref="Shutdown"/> already ran, LiveSplit isn't connected to a game or the
    ///     module isn't loaded.
    /// </exception>
    public PluginStringWatcher WatchString(int length, ReadStringType type, string module, long baseOffset, params int[] offsets)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        _ = PluginMemory.ToStringType(type);
        ArgumentNullException.ThrowIfNull(offsets);

        return WatchString(length, type, Memory.Modules[module], baseOffset, offsets);
    }

    /// <inheritdoc cref="WatchString(int, ReadStringType, long, int[])"/>
    /// <summary>
    ///     Creates a watcher of a string at the end of a pointer path that starts in a module.
    /// </summary>
    /// <param name="length">
    ///     The number of units of the encoding to read, bytes for ASCII and UTF8 and chars for UTF16. AutoDetect counts in the unit of
    ///     the encoding it picks. The string ends at the 1st 0 in them.
    /// </param>
    /// <param name="type">The encoding of the string.</param>
    /// <param name="module">The module, like <c>Memory.MainModule</c>.</param>
    /// <param name="baseOffset">The offset of the start from the base of the module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    public PluginStringWatcher WatchString(int length, ReadStringType type, PluginModule module, long baseOffset, params int[] offsets)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        _ = PluginMemory.ToStringType(type);
        ArgumentNullException.ThrowIfNull(offsets);

        return WatchString(length, type, PluginMemory.Start(module, baseOffset), offsets);
    }

    /// <inheritdoc cref="WatchString(int, ReadStringType, long, int[])"/>
    /// <summary>
    ///     Creates a watcher of a string at the end of a pointer path that starts at an address.
    /// </summary>
    /// <param name="length">
    ///     The number of units of the encoding to read, bytes for ASCII and UTF8 and chars for UTF16. AutoDetect counts in the unit of
    ///     the encoding it picks. The string ends at the 1st 0 in them.
    /// </param>
    /// <param name="type">The encoding of the string.</param>
    /// <param name="address">The address of the start.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    public PluginStringWatcher WatchString(int length, ReadStringType type, IntPtr address, params int[] offsets)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        var stringType = PluginMemory.ToStringType(type);
        ArgumentNullException.ThrowIfNull(offsets);

        var path = new PointerPath((Address)address, PluginMemory.Widen(offsets));

        return new(_ticks, new StringWatcher(_ticks, Memory.Remote, path, stringType, length), _log!);
    }

    /// <summary>
    ///     Reads the value at the end of a chain once, without a watcher.
    /// </summary>
    /// <remarks>
    ///     Reads every step again, so use it for a value a script needs once, like in <c>init {}</c>.
    ///     A struct value gets its members by name and an object address is an <see cref="IntPtr"/>.
    /// </remarks>
    /// <param name="chain">The chain, like <c>vars.AslHelp.Unreal.GWorld.GameState.Level</c>.</param>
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

        return ScriptValue.From(chain.Read().Unwrap());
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

        return chain.Read<T>().Unwrap();
    }

    /// <summary>
    ///     Reads the value at the end of a chain once like <see cref="Read(MemberChain)"/>, but returns <see langword="false"/> instead
    ///     of throwing when the chain doesn't read.
    /// </summary>
    /// <remarks>
    ///     A chain doesn't read when a member is misspelled, an object on the way is null or a read of the game fails.
    ///     A wrong argument still throws, like a null chain.
    /// </remarks>
    /// <param name="value">The value. <see langword="null"/> when the chain didn't read.</param>
    /// <param name="chain">The chain, like <c>vars.AslHelp.Unreal.GWorld.GameState.Level</c>.</param>
    /// <returns>
    ///     <see langword="true"/> when the chain read.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="chain"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet or <see cref="Shutdown"/> already ran.
    /// </exception>
    public bool TryRead(out object? value, MemberChain chain)
    {
        ArgumentNullException.ThrowIfNull(chain);
        ThrowIfNotReady();

        bool read = chain.Read().TryUnwrap(out value);
        value = ScriptValue.From(value);

        return read;
    }

    /// <summary>
    ///     Reads the value of type <typeparamref name="T"/> at the end of a chain once like <see cref="Read{T}(MemberChain)"/>, but
    ///     returns <see langword="false"/> instead of throwing when the chain doesn't read or its value isn't a <typeparamref name="T"/>.
    /// </summary>
    /// <remarks>
    ///     A wrong argument still throws, like a null chain.
    /// </remarks>
    /// <typeparam name="T">The type of the value, like <see langword="int"/>.</typeparam>
    /// <param name="value">The value. The default of <typeparamref name="T"/> when the chain didn't read.</param>
    /// <param name="chain">The chain.</param>
    /// <returns>
    ///     <see langword="true"/> when the chain read a <typeparamref name="T"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="chain"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet or <see cref="Shutdown"/> already ran.
    /// </exception>
    public bool TryRead<T>([MaybeNullWhen(false)] out T value, MemberChain chain)
    {
        ArgumentNullException.ThrowIfNull(chain);
        ThrowIfNotReady();

        return chain.Read<T>().TryUnwrap(out value);
    }
}

