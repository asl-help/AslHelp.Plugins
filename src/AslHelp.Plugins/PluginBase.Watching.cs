using AslHelp.Memory;
using AslHelp.Memory.Watching;
using System;

namespace AslHelp.Plugins;

public abstract partial class PluginBase
{
    /// <summary>
    ///     Creates a watcher of a value at a pointer path that starts at an offset in the main module.
    /// </summary>
    /// <remarks>
    ///     Register it with <c>Watchers["name"] = ...</c>. Each offset reads a pointer at the location and adds the offset.
    /// </remarks>
    /// <typeparam name="T">The type of the value, like <see langword="int"/> or <see langword="float"/>.</typeparam>
    /// <param name="baseOffset">The offset from the start of the main module.</param>
    /// <param name="offsets">The offsets of the pointer path.</param>
    /// <returns>
    ///     The watcher, which reads on the ticks of the plugin.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/> or <see cref="UIntPtr"/>, <see cref="Initialize()"/> didn't run yet,
    ///     <see cref="Shutdown"/> already ran or LiveSplit isn't connected to a game.
    /// </exception>
    public MemoryWatcher<T> Watch<T>(long baseOffset, params long[] offsets)
        where T : unmanaged
    {
        ThrowIfPointer<T>();

        var memory = Memory;

        return new(_ticks, memory.Remote, memory.Start(baseOffset), offsets);
    }

    /// <summary>
    ///     Creates a watcher of a value at a pointer path that starts at an offset in a module.
    /// </summary>
    /// <typeparam name="T">The type of the value, like <see langword="int"/> or <see langword="float"/>.</typeparam>
    /// <param name="module">The file name of the module, like <c>game.dll</c>.</param>
    /// <param name="baseOffset">The offset from the start of the module.</param>
    /// <param name="offsets">The offsets of the pointer path.</param>
    /// <returns>
    ///     The watcher, which reads on the ticks of the plugin.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/> or <see cref="UIntPtr"/>, <see cref="Initialize()"/> didn't run yet,
    ///     <see cref="Shutdown"/> already ran, LiveSplit isn't connected to a game or the module isn't loaded.
    /// </exception>
    public MemoryWatcher<T> Watch<T>(string module, long baseOffset, params long[] offsets)
        where T : unmanaged
    {
        ThrowIfPointer<T>();

        var memory = Memory;

        return new(_ticks, memory.Remote, memory.Start(module, baseOffset), offsets);
    }

    /// <summary>
    ///     Creates a watcher of a value at a pointer path that starts at an address.
    /// </summary>
    /// <typeparam name="T">The type of the value, like <see langword="int"/> or <see langword="float"/>.</typeparam>
    /// <param name="address">The address the path starts at.</param>
    /// <param name="offsets">The offsets of the pointer path.</param>
    /// <returns>
    ///     The watcher, which reads on the ticks of the plugin.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/> or <see cref="UIntPtr"/>, <see cref="Initialize()"/> didn't run yet,
    ///     <see cref="Shutdown"/> already ran or LiveSplit isn't connected to a game.
    /// </exception>
    public MemoryWatcher<T> Watch<T>(IntPtr address, params long[] offsets)
        where T : unmanaged
    {
        ThrowIfPointer<T>();

        return new(_ticks, Memory.Remote, PluginMemory.ToAddress(address), offsets);
    }

    /// <summary>
    ///     Creates a watcher of consecutive values at a pointer path that starts at an offset in the main module.
    /// </summary>
    /// <remarks>
    ///     The watcher compares the values 1 by 1, so <c>Changed</c> is <see langword="true"/> when any value changed.
    /// </remarks>
    /// <typeparam name="T">The type of a value, like <see langword="int"/> or <see langword="float"/>.</typeparam>
    /// <param name="length">The number of values.</param>
    /// <param name="baseOffset">The offset from the start of the main module.</param>
    /// <param name="offsets">The offsets of the pointer path.</param>
    /// <returns>
    ///     The watcher, which reads on the ticks of the plugin.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="length"/> is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/> or <see cref="UIntPtr"/>, <see cref="Initialize()"/> didn't run yet,
    ///     <see cref="Shutdown"/> already ran or LiveSplit isn't connected to a game.
    /// </exception>
    public ArrayWatcher<T> WatchArray<T>(int length, long baseOffset, params long[] offsets)
        where T : unmanaged
    {
        ThrowIfPointer<T>();

        var memory = Memory;

        return new(_ticks, memory.Remote, length, memory.Start(baseOffset), offsets);
    }

    /// <summary>
    ///     Creates a watcher of consecutive values at a pointer path that starts at an offset in a module.
    /// </summary>
    /// <typeparam name="T">The type of a value, like <see langword="int"/> or <see langword="float"/>.</typeparam>
    /// <param name="length">The number of values.</param>
    /// <param name="module">The file name of the module, like <c>game.dll</c>.</param>
    /// <param name="baseOffset">The offset from the start of the module.</param>
    /// <param name="offsets">The offsets of the pointer path.</param>
    /// <returns>
    ///     The watcher, which reads on the ticks of the plugin.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="length"/> is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/> or <see cref="UIntPtr"/>, <see cref="Initialize()"/> didn't run yet,
    ///     <see cref="Shutdown"/> already ran, LiveSplit isn't connected to a game or the module isn't loaded.
    /// </exception>
    public ArrayWatcher<T> WatchArray<T>(int length, string module, long baseOffset, params long[] offsets)
        where T : unmanaged
    {
        ThrowIfPointer<T>();

        var memory = Memory;

        return new(_ticks, memory.Remote, length, memory.Start(module, baseOffset), offsets);
    }

    /// <summary>
    ///     Creates a watcher of consecutive values at a pointer path that starts at an address.
    /// </summary>
    /// <typeparam name="T">The type of a value, like <see langword="int"/> or <see langword="float"/>.</typeparam>
    /// <param name="length">The number of values.</param>
    /// <param name="address">The address the path starts at.</param>
    /// <param name="offsets">The offsets of the pointer path.</param>
    /// <returns>
    ///     The watcher, which reads on the ticks of the plugin.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="length"/> is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/> or <see cref="UIntPtr"/>, <see cref="Initialize()"/> didn't run yet,
    ///     <see cref="Shutdown"/> already ran or LiveSplit isn't connected to a game.
    /// </exception>
    public ArrayWatcher<T> WatchArray<T>(int length, IntPtr address, params long[] offsets)
        where T : unmanaged
    {
        ThrowIfPointer<T>();

        return new(_ticks, Memory.Remote, length, PluginMemory.ToAddress(address), offsets);
    }

    /// <summary>
    ///     Creates a watcher of a UTF-8 string at a pointer path that starts at an offset in the main module.
    /// </summary>
    /// <param name="length">The number of bytes to read. The string ends at the 1st 0 byte in them.</param>
    /// <param name="baseOffset">The offset from the start of the main module.</param>
    /// <param name="offsets">The offsets of the pointer path.</param>
    /// <returns>
    ///     The watcher, which reads on the ticks of the plugin.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="length"/> is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet, <see cref="Shutdown"/> already ran or LiveSplit isn't connected to a game.
    /// </exception>
    public StringWatcher WatchString(int length, long baseOffset, params long[] offsets)
    {
        var memory = Memory;

        return new(_ticks, memory.Remote, length, StringType.Utf8, memory.Start(baseOffset), offsets);
    }

    /// <summary>
    ///     Creates a watcher of a UTF-8 string at a pointer path that starts at an offset in a module.
    /// </summary>
    /// <param name="length">The number of bytes to read. The string ends at the 1st 0 byte in them.</param>
    /// <param name="module">The file name of the module, like <c>game.dll</c>.</param>
    /// <param name="baseOffset">The offset from the start of the module.</param>
    /// <param name="offsets">The offsets of the pointer path.</param>
    /// <returns>
    ///     The watcher, which reads on the ticks of the plugin.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="length"/> is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet, <see cref="Shutdown"/> already ran, LiveSplit isn't connected to a game
    ///     or the module isn't loaded.
    /// </exception>
    public StringWatcher WatchString(int length, string module, long baseOffset, params long[] offsets)
    {
        var memory = Memory;

        return new(_ticks, memory.Remote, length, StringType.Utf8, memory.Start(module, baseOffset), offsets);
    }

    /// <summary>
    ///     Creates a watcher of a UTF-8 string at a pointer path that starts at an address.
    /// </summary>
    /// <param name="length">The number of bytes to read. The string ends at the 1st 0 byte in them.</param>
    /// <param name="address">The address the path starts at.</param>
    /// <param name="offsets">The offsets of the pointer path.</param>
    /// <returns>
    ///     The watcher, which reads on the ticks of the plugin.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="length"/> is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet, <see cref="Shutdown"/> already ran or LiveSplit isn't connected to a game.
    /// </exception>
    public StringWatcher WatchString(int length, IntPtr address, params long[] offsets)
    {
        return new(_ticks, Memory.Remote, length, StringType.Utf8, PluginMemory.ToAddress(address), offsets);
    }

    /// <summary>
    ///     Creates a watcher of a UTF-16 string at a pointer path that starts at an offset in the main module.
    /// </summary>
    /// <param name="length">The number of chars to read. The string ends at the 1st 0 char in them.</param>
    /// <param name="baseOffset">The offset from the start of the main module.</param>
    /// <param name="offsets">The offsets of the pointer path.</param>
    /// <returns>
    ///     The watcher, which reads on the ticks of the plugin.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="length"/> is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet, <see cref="Shutdown"/> already ran or LiveSplit isn't connected to a game.
    /// </exception>
    public StringWatcher WatchStringUtf16(int length, long baseOffset, params long[] offsets)
    {
        var memory = Memory;

        return new(_ticks, memory.Remote, length, StringType.Utf16, memory.Start(baseOffset), offsets);
    }

    /// <summary>
    ///     Creates a watcher of a UTF-16 string at a pointer path that starts at an offset in a module.
    /// </summary>
    /// <param name="length">The number of chars to read. The string ends at the 1st 0 char in them.</param>
    /// <param name="module">The file name of the module, like <c>game.dll</c>.</param>
    /// <param name="baseOffset">The offset from the start of the module.</param>
    /// <param name="offsets">The offsets of the pointer path.</param>
    /// <returns>
    ///     The watcher, which reads on the ticks of the plugin.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="length"/> is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet, <see cref="Shutdown"/> already ran, LiveSplit isn't connected to a game
    ///     or the module isn't loaded.
    /// </exception>
    public StringWatcher WatchStringUtf16(int length, string module, long baseOffset, params long[] offsets)
    {
        var memory = Memory;

        return new(_ticks, memory.Remote, length, StringType.Utf16, memory.Start(module, baseOffset), offsets);
    }

    /// <summary>
    ///     Creates a watcher of a UTF-16 string at a pointer path that starts at an address.
    /// </summary>
    /// <param name="length">The number of chars to read. The string ends at the 1st 0 char in them.</param>
    /// <param name="address">The address the path starts at.</param>
    /// <param name="offsets">The offsets of the pointer path.</param>
    /// <returns>
    ///     The watcher, which reads on the ticks of the plugin.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="length"/> is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet, <see cref="Shutdown"/> already ran or LiveSplit isn't connected to a game.
    /// </exception>
    public StringWatcher WatchStringUtf16(int length, IntPtr address, params long[] offsets)
    {
        return new(_ticks, Memory.Remote, length, StringType.Utf16, PluginMemory.ToAddress(address), offsets);
    }

    // Throw at once, because AslHelp.Memory can't read a type of the host size and the watcher would stay at 0 without a log line.
    private static void ThrowIfPointer<T>()
    {
        if (typeof(T) == typeof(IntPtr) || typeof(T) == typeof(UIntPtr))
        {
            throw new InvalidOperationException(SR.FormatWatchPointerType(typeof(T).Name));
        }
    }
}
