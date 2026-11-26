using AslHelp.Memory;
using AslHelp.Memory.Remote;
using AslHelp.Plugins.Errors;
using LiveSplit.ComponentUtil;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace AslHelp.Plugins;

/// <summary>
///     Provides reads, writes, modules and signature scans of the game process.
/// </summary>
/// <remarks>
///     A read or a write takes a pointer path that starts at an offset into the main module, an offset into a module or an address,
///     like <c>Read&lt;int&gt;("game.dll", 0x1234, 0x10)</c>.
///     The memory belongs to 1 game process, so a script gets it again from <see cref="PluginBase.Memory"/> in <c>init {}</c>.
/// </remarks>
public sealed partial class PluginMemory
{
    private PluginModule? _mainModule;

    /// <summary>
    ///     Initializes a new instance of the <see cref="PluginMemory"/> class.
    /// </summary>
    /// <param name="remote">The opened memory of the game process, which <see cref="Close"/> disposes.</param>
    internal PluginMemory(RemoteProcessMemory remote)
    {
        Remote = remote;
        Modules = new(this);
    }

    /// <summary>
    ///     Gets the executable of the game process.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     Windows didn't list the modules of the game process or the game process changed.
    /// </exception>
    public PluginModule MainModule => Unwrap(FindMainModule());

    /// <summary>
    ///     Gets the loaded modules of the game process by file name, like <c>Modules["game.dll"]</c>.
    /// </summary>
    public PluginModules Modules { get; }

    /// <summary>
    ///     Gets the size of a pointer in the game process in bytes, 4 or 8.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     The game process changed.
    /// </exception>
    public int PointerSize => Remote.Layout.PointerSize;

    /// <summary>
    ///     Gets a value indicating whether the game process changed, which closed this memory.
    /// </summary>
    internal bool IsClosed { get; private set; }

    /// <summary>
    ///     Gets the opened memory of the game process, which engines and the watchers of the plugin read.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     The game process changed.
    /// </exception>
    internal RemoteProcessMemory Remote => IsClosed ? throw new InvalidOperationException(SR.MemoryClosed) : field;

    /// <summary>
    ///     Reads a value at the end of a pointer path that starts in the main module.
    /// </summary>
    /// <remarks>
    ///     The path reads the pointer at the start and adds the next offset, once per offset, like a LiveSplit <c>DeepPointer</c>.
    /// </remarks>
    /// <typeparam name="T">The type of the value, like <see langword="int"/> or <see langword="float"/>.</typeparam>
    /// <param name="baseOffset">The offset of the start from the base of the main module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <returns>
    ///     The value.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>, a pointer on the path or the read failed.
    /// </exception>
    public T Read<T>(long baseOffset, params int[] offsets)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(offsets);
        ThrowIfPointer<T>();

        return Read<T>(MainModule, baseOffset, offsets);
    }

    /// <inheritdoc cref="Read{T}(long, int[])"/>
    /// <summary>
    ///     Reads a value at the end of a pointer path that starts in a module.
    /// </summary>
    /// <param name="module">The file name of the module, like <c>game.dll</c>, which matches ignoring case.</param>
    /// <param name="baseOffset">The offset of the start from the base of the module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>, the module isn't loaded or a pointer on the path or the read failed.
    /// </exception>
    public T Read<T>(string module, long baseOffset, params int[] offsets)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(offsets);
        ThrowIfPointer<T>();

        return Read<T>(Modules[module], baseOffset, offsets);
    }

    /// <inheritdoc cref="Read{T}(string, long, int[])"/>
    /// <summary>
    ///     Reads a value at the end of a pointer path that starts in a module.
    /// </summary>
    /// <param name="module">The module, like <see cref="MainModule"/>.</param>
    /// <param name="baseOffset">The offset of the start from the base of the module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>, a pointer on the path or the read failed.
    /// </exception>
    public T Read<T>(PluginModule module, long baseOffset, params int[] offsets)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(offsets);
        ThrowIfPointer<T>();

        return Read<T>(Start(module, baseOffset), offsets);
    }

    /// <inheritdoc cref="Read{T}(long, int[])"/>
    /// <summary>
    ///     Reads a value at the end of a pointer path that starts at an address.
    /// </summary>
    /// <param name="address">The address of the start.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    public T Read<T>(IntPtr address, params int[] offsets)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(offsets);
        ThrowIfPointer<T>();

        return Unwrap(Remote.Read<T>(End(address, offsets)));
    }

    /// <summary>
    ///     Reads consecutive values at the end of a pointer path that starts in the main module.
    /// </summary>
    /// <remarks>
    ///     The path works like the path of <see cref="Read{T}(long, int[])"/>.
    /// </remarks>
    /// <typeparam name="T">The type of a value, like <see langword="int"/> or <see langword="float"/>.</typeparam>
    /// <param name="length">The number of values.</param>
    /// <param name="baseOffset">The offset of the start from the base of the main module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <returns>
    ///     The values.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="length"/> is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>, a pointer on the path or the read failed.
    /// </exception>
    public T[] ReadArray<T>(int length, long baseOffset, params int[] offsets)
        where T : unmanaged
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentNullException.ThrowIfNull(offsets);
        ThrowIfPointer<T>();

        return ReadArray<T>(length, MainModule, baseOffset, offsets);
    }

    /// <inheritdoc cref="ReadArray{T}(int, long, int[])"/>
    /// <summary>
    ///     Reads consecutive values at the end of a pointer path that starts in a module.
    /// </summary>
    /// <param name="length">The number of values.</param>
    /// <param name="module">The file name of the module, like <c>game.dll</c>, which matches ignoring case.</param>
    /// <param name="baseOffset">The offset of the start from the base of the module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>, the module isn't loaded or a pointer on the path or the read failed.
    /// </exception>
    public T[] ReadArray<T>(int length, string module, long baseOffset, params int[] offsets)
        where T : unmanaged
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentNullException.ThrowIfNull(offsets);
        ThrowIfPointer<T>();

        return ReadArray<T>(length, Modules[module], baseOffset, offsets);
    }

    /// <inheritdoc cref="ReadArray{T}(int, string, long, int[])"/>
    /// <summary>
    ///     Reads consecutive values at the end of a pointer path that starts in a module.
    /// </summary>
    /// <param name="length">The number of values.</param>
    /// <param name="module">The module, like <see cref="MainModule"/>.</param>
    /// <param name="baseOffset">The offset of the start from the base of the module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>, a pointer on the path or the read failed.
    /// </exception>
    public T[] ReadArray<T>(int length, PluginModule module, long baseOffset, params int[] offsets)
        where T : unmanaged
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentNullException.ThrowIfNull(offsets);
        ThrowIfPointer<T>();

        return ReadArray<T>(length, Start(module, baseOffset), offsets);
    }

    /// <inheritdoc cref="ReadArray{T}(int, long, int[])"/>
    /// <summary>
    ///     Reads consecutive values at the end of a pointer path that starts at an address.
    /// </summary>
    /// <param name="length">The number of values.</param>
    /// <param name="address">The address of the start.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    public T[] ReadArray<T>(int length, IntPtr address, params int[] offsets)
        where T : unmanaged
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentNullException.ThrowIfNull(offsets);
        ThrowIfPointer<T>();

        return Unwrap(Remote.ReadArray<T>(End(address, offsets), length));
    }

    /// <summary>
    ///     Reads the pointer at the end of a pointer path that starts in the main module.
    /// </summary>
    /// <remarks>
    ///     The path works like the path of <see cref="Read{T}(long, int[])"/>. The pointer has the size of a pointer of the game.
    /// </remarks>
    /// <param name="baseOffset">The offset of the start from the base of the main module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <returns>
    ///     The pointer.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     A pointer on the path or the read failed.
    /// </exception>
    public IntPtr ReadPointer(long baseOffset, params int[] offsets)
    {
        ArgumentNullException.ThrowIfNull(offsets);

        return ReadPointer(MainModule, baseOffset, offsets);
    }

    /// <inheritdoc cref="ReadPointer(long, int[])"/>
    /// <summary>
    ///     Reads the pointer at the end of a pointer path that starts in a module.
    /// </summary>
    /// <param name="module">The file name of the module, like <c>game.dll</c>, which matches ignoring case.</param>
    /// <param name="baseOffset">The offset of the start from the base of the module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The module isn't loaded or a pointer on the path or the read failed.
    /// </exception>
    public IntPtr ReadPointer(string module, long baseOffset, params int[] offsets)
    {
        ArgumentNullException.ThrowIfNull(offsets);

        return ReadPointer(Modules[module], baseOffset, offsets);
    }

    /// <inheritdoc cref="ReadPointer(string, long, int[])"/>
    /// <summary>
    ///     Reads the pointer at the end of a pointer path that starts in a module.
    /// </summary>
    /// <param name="module">The module, like <see cref="MainModule"/>.</param>
    /// <param name="baseOffset">The offset of the start from the base of the module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     A pointer on the path or the read failed.
    /// </exception>
    public IntPtr ReadPointer(PluginModule module, long baseOffset, params int[] offsets)
    {
        ArgumentNullException.ThrowIfNull(offsets);

        return ReadPointer(Start(module, baseOffset), offsets);
    }

    /// <inheritdoc cref="ReadPointer(long, int[])"/>
    /// <summary>
    ///     Reads the pointer at the end of a pointer path that starts at an address.
    /// </summary>
    /// <param name="address">The address of the start.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    public IntPtr ReadPointer(IntPtr address, params int[] offsets)
    {
        ArgumentNullException.ThrowIfNull(offsets);

        return (IntPtr)Unwrap(Remote.ReadPointer(End(address, offsets)));
    }

    /// <summary>
    ///     Follows a pointer path that starts in the main module.
    /// </summary>
    /// <remarks>
    ///     The path works like the path of <see cref="Read{T}(long, int[])"/>.
    /// </remarks>
    /// <param name="baseOffset">The offset of the start from the base of the main module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <returns>
    ///     The address at the end of the path.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     A pointer on the path failed.
    /// </exception>
    public IntPtr Deref(long baseOffset, params int[] offsets)
    {
        ArgumentNullException.ThrowIfNull(offsets);

        return Deref(MainModule, baseOffset, offsets);
    }

    /// <inheritdoc cref="Deref(long, int[])"/>
    /// <summary>
    ///     Follows a pointer path that starts in a module.
    /// </summary>
    /// <param name="module">The file name of the module, like <c>game.dll</c>, which matches ignoring case.</param>
    /// <param name="baseOffset">The offset of the start from the base of the module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The module isn't loaded or a pointer on the path failed.
    /// </exception>
    public IntPtr Deref(string module, long baseOffset, params int[] offsets)
    {
        ArgumentNullException.ThrowIfNull(offsets);

        return Deref(Modules[module], baseOffset, offsets);
    }

    /// <inheritdoc cref="Deref(string, long, int[])"/>
    /// <summary>
    ///     Follows a pointer path that starts in a module.
    /// </summary>
    /// <param name="module">The module, like <see cref="MainModule"/>.</param>
    /// <param name="baseOffset">The offset of the start from the base of the module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     A pointer on the path failed.
    /// </exception>
    public IntPtr Deref(PluginModule module, long baseOffset, params int[] offsets)
    {
        ArgumentNullException.ThrowIfNull(offsets);

        return Deref(Start(module, baseOffset), offsets);
    }

    /// <inheritdoc cref="Deref(long, int[])"/>
    /// <summary>
    ///     Follows a pointer path that starts at an address.
    /// </summary>
    /// <param name="address">The address of the start.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    public IntPtr Deref(IntPtr address, params int[] offsets)
    {
        ArgumentNullException.ThrowIfNull(offsets);

        return (IntPtr)End(address, offsets);
    }

    /// <summary>
    ///     Reads a string at the end of a pointer path that starts in the main module.
    /// </summary>
    /// <remarks>
    ///     The path works like the path of <see cref="Read{T}(long, int[])"/>.
    /// </remarks>
    /// <param name="length">
    ///     The number of units of the encoding to read, bytes for ASCII and UTF8 and chars for UTF16. AutoDetect counts in the unit of
    ///     the encoding it picks. The string ends at the 1st 0 in them.
    /// </param>
    /// <param name="type">The encoding of the string.</param>
    /// <param name="baseOffset">The offset of the start from the base of the main module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <returns>
    ///     The string.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="type"/> isn't a value of <see cref="ReadStringType"/> or <paramref name="length"/> is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     A pointer on the path or the read failed.
    /// </exception>
    public string ReadString(int length, ReadStringType type, long baseOffset, params int[] offsets)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        _ = ToStringType(type);
        ArgumentNullException.ThrowIfNull(offsets);

        return ReadString(length, type, MainModule, baseOffset, offsets);
    }

    /// <inheritdoc cref="ReadString(int, ReadStringType, long, int[])"/>
    /// <summary>
    ///     Reads a string at the end of a pointer path that starts in a module.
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
    ///     The module isn't loaded or a pointer on the path or the read failed.
    /// </exception>
    public string ReadString(int length, ReadStringType type, string module, long baseOffset, params int[] offsets)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        _ = ToStringType(type);
        ArgumentNullException.ThrowIfNull(offsets);

        return ReadString(length, type, Modules[module], baseOffset, offsets);
    }

    /// <inheritdoc cref="ReadString(int, ReadStringType, string, long, int[])"/>
    /// <summary>
    ///     Reads a string at the end of a pointer path that starts in a module.
    /// </summary>
    /// <param name="length">
    ///     The number of units of the encoding to read, bytes for ASCII and UTF8 and chars for UTF16. AutoDetect counts in the unit of
    ///     the encoding it picks. The string ends at the 1st 0 in them.
    /// </param>
    /// <param name="type">The encoding of the string.</param>
    /// <param name="module">The module, like <see cref="MainModule"/>.</param>
    /// <param name="baseOffset">The offset of the start from the base of the module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     A pointer on the path or the read failed.
    /// </exception>
    public string ReadString(int length, ReadStringType type, PluginModule module, long baseOffset, params int[] offsets)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        _ = ToStringType(type);
        ArgumentNullException.ThrowIfNull(offsets);

        return ReadString(length, type, Start(module, baseOffset), offsets);
    }

    /// <inheritdoc cref="ReadString(int, ReadStringType, long, int[])"/>
    /// <summary>
    ///     Reads a string at the end of a pointer path that starts at an address.
    /// </summary>
    /// <param name="length">
    ///     The number of units of the encoding to read, bytes for ASCII and UTF8 and chars for UTF16. AutoDetect counts in the unit of
    ///     the encoding it picks. The string ends at the 1st 0 in them.
    /// </param>
    /// <param name="type">The encoding of the string.</param>
    /// <param name="address">The address of the start.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    public string ReadString(int length, ReadStringType type, IntPtr address, params int[] offsets)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        var stringType = ToStringType(type);
        ArgumentNullException.ThrowIfNull(offsets);

        return Unwrap(Remote.ReadString(End(address, offsets), length, stringType));
    }

    /// <summary>
    ///     Writes a value at the end of a pointer path that starts in the main module.
    /// </summary>
    /// <remarks>
    ///     The path works like the path of <see cref="Read{T}(long, int[])"/>.
    /// </remarks>
    /// <typeparam name="T">The type of the value, like <see langword="int"/> or <see langword="float"/>.</typeparam>
    /// <param name="value">The value.</param>
    /// <param name="baseOffset">The offset of the start from the base of the main module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>, a pointer on the path or the write failed.
    /// </exception>
    public void Write<T>(T value, long baseOffset, params int[] offsets)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(offsets);
        ThrowIfPointer<T>();

        Write(value, MainModule, baseOffset, offsets);
    }

    /// <inheritdoc cref="Write{T}(T, long, int[])"/>
    /// <summary>
    ///     Writes a value at the end of a pointer path that starts in a module.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="module">The file name of the module, like <c>game.dll</c>, which matches ignoring case.</param>
    /// <param name="baseOffset">The offset of the start from the base of the module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>, the module isn't loaded or a pointer on the path or the write failed.
    /// </exception>
    public void Write<T>(T value, string module, long baseOffset, params int[] offsets)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(offsets);
        ThrowIfPointer<T>();

        Write(value, Modules[module], baseOffset, offsets);
    }

    /// <inheritdoc cref="Write{T}(T, string, long, int[])"/>
    /// <summary>
    ///     Writes a value at the end of a pointer path that starts in a module.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="module">The module, like <see cref="MainModule"/>.</param>
    /// <param name="baseOffset">The offset of the start from the base of the module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>, a pointer on the path or the write failed.
    /// </exception>
    public void Write<T>(T value, PluginModule module, long baseOffset, params int[] offsets)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(offsets);
        ThrowIfPointer<T>();

        Write(value, Start(module, baseOffset), offsets);
    }

    /// <inheritdoc cref="Write{T}(T, long, int[])"/>
    /// <summary>
    ///     Writes a value at the end of a pointer path that starts at an address.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="address">The address of the start.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    public void Write<T>(T value, IntPtr address, params int[] offsets)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(offsets);
        ThrowIfPointer<T>();

        Unwrap(WriteValue(End(address, offsets), value));
    }

    /// <summary>
    ///     Writes consecutive values at the end of a pointer path that starts in the main module.
    /// </summary>
    /// <remarks>
    ///     The path works like the path of <see cref="Read{T}(long, int[])"/>.
    /// </remarks>
    /// <typeparam name="T">The type of a value, like <see langword="int"/> or <see langword="float"/>.</typeparam>
    /// <param name="values">The values.</param>
    /// <param name="baseOffset">The offset of the start from the base of the main module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="values"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>, a pointer on the path or the write failed.
    /// </exception>
    public void WriteArray<T>(T[] values, long baseOffset, params int[] offsets)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(offsets);
        ThrowIfPointer<T>();

        WriteArray(values, MainModule, baseOffset, offsets);
    }

    /// <inheritdoc cref="WriteArray{T}(T[], long, int[])"/>
    /// <summary>
    ///     Writes consecutive values at the end of a pointer path that starts in a module.
    /// </summary>
    /// <param name="values">The values.</param>
    /// <param name="module">The file name of the module, like <c>game.dll</c>, which matches ignoring case.</param>
    /// <param name="baseOffset">The offset of the start from the base of the module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="values"/>, <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>, the module isn't loaded or a pointer on the path or the write failed.
    /// </exception>
    public void WriteArray<T>(T[] values, string module, long baseOffset, params int[] offsets)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(offsets);
        ThrowIfPointer<T>();

        WriteArray(values, Modules[module], baseOffset, offsets);
    }

    /// <inheritdoc cref="WriteArray{T}(T[], string, long, int[])"/>
    /// <summary>
    ///     Writes consecutive values at the end of a pointer path that starts in a module.
    /// </summary>
    /// <param name="values">The values.</param>
    /// <param name="module">The module, like <see cref="MainModule"/>.</param>
    /// <param name="baseOffset">The offset of the start from the base of the module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="values"/>, <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>, a pointer on the path or the write failed.
    /// </exception>
    public void WriteArray<T>(T[] values, PluginModule module, long baseOffset, params int[] offsets)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(offsets);
        ThrowIfPointer<T>();

        WriteArray(values, Start(module, baseOffset), offsets);
    }

    /// <inheritdoc cref="WriteArray{T}(T[], long, int[])"/>
    /// <summary>
    ///     Writes consecutive values at the end of a pointer path that starts at an address.
    /// </summary>
    /// <param name="values">The values.</param>
    /// <param name="address">The address of the start.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    public void WriteArray<T>(T[] values, IntPtr address, params int[] offsets)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(offsets);
        ThrowIfPointer<T>();

        Unwrap(Remote.Write(End(address, offsets), MemoryMarshal.AsBytes(values.AsSpan())));
    }

    /// <summary>
    ///     Lists the loaded modules of the game process.
    /// </summary>
    /// <returns>
    ///     The modules, with the executable 1st.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     Windows didn't list the modules or the game process changed.
    /// </exception>
    internal IReadOnlyList<MemoryModule> ListModules()
    {
        return Unwrap(Remote.GetModules());
    }

    /// <summary>
    ///     Finds a loaded module of the game process.
    /// </summary>
    /// <param name="name">The file name of the module, which matches ignoring case.</param>
    /// <returns>
    ///     The module or <see langword="null"/> when it isn't loaded.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     Windows didn't list the modules of the game process.
    /// </exception>
    internal PluginModule? FindModule(string name)
    {
        return Unwrap(Modules.Find(name));
    }

    /// <summary>
    ///     Closes the memory of the game process. Every later read throws.
    /// </summary>
    internal void Close()
    {
        Remote.Dispose();
        IsClosed = true;
    }

    /// <summary>
    ///     Throws when a type has the size of a pointer, because that size depends on the game.
    /// </summary>
    /// <remarks>
    ///     An <see cref="IntPtr"/> of a read or a write would take the size of a pointer of LiveSplit. A watcher of an <see cref="Address"/>
    ///     would give the <see cref="IntPtr"/> of a script, which the typed <c>Current</c> can't cast back.
    /// </remarks>
    /// <typeparam name="T">The type.</typeparam>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>.
    /// </exception>
    internal static void ThrowIfPointer<T>()
    {
        if (typeof(T) == typeof(IntPtr) || typeof(T) == typeof(UIntPtr) || typeof(T) == typeof(Address))
        {
            throw new InvalidOperationException(SR.FormatPointerTypeUnsupported(typeof(T).Name));
        }
    }

    /// <summary>
    ///     Gets the start of a pointer path in a module.
    /// </summary>
    /// <param name="module">The module.</param>
    /// <param name="baseOffset">The offset of the start from the base of the module.</param>
    /// <returns>
    ///     The address of the start.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> is <see langword="null"/>.
    /// </exception>
    internal static IntPtr Start(PluginModule module, long baseOffset)
    {
        ArgumentNullException.ThrowIfNull(module);

        return (IntPtr)((long)module.Base + baseOffset);
    }

    /// <summary>
    ///     Converts the offsets of a script to the offsets of the memory, which takes them as <see langword="long"/> values.
    /// </summary>
    /// <param name="offsets">The offsets.</param>
    /// <returns>
    ///     The offsets as <see langword="long"/> values.
    /// </returns>
    internal static long[] Widen(int[] offsets)
    {
        return Array.ConvertAll(offsets, static offset => (long)offset);
    }

    /// <summary>
    ///     Converts a string type of LiveSplit to the string type of the memory.
    /// </summary>
    /// <param name="type">The string type a script passes.</param>
    /// <returns>
    ///     The string type.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="type"/> isn't a value of <see cref="ReadStringType"/>.
    /// </exception>
    internal static StringType ToStringType(ReadStringType type)
    {
        return type switch
        {
            ReadStringType.AutoDetect => StringType.AutoDetect,
            ReadStringType.ASCII => StringType.Ascii,
            ReadStringType.UTF8 => StringType.Utf8,
            ReadStringType.UTF16 => StringType.Utf16,
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, SR.FormatStringTypeInvalid(type)),
        };
    }

    /// <summary>
    ///     Follows a pointer path from an address.
    /// </summary>
    /// <param name="address">The address of the start.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <returns>
    ///     The address at the end of the path or a failure when a pointer on the way doesn't read.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    private Result<Address> Follow(IntPtr address, int[] offsets)
    {
        // Skip the copy of the offsets for a path without any.
        return offsets.Length == 0 ? (Address)address : Remote.Deref((Address)address, Widen(offsets));
    }

    private static T Unwrap<T>(Result<T> result)
    {
        return result.TryUnwrap(out var value, out var error) ? value : throw new InvalidOperationException(error.Message);
    }

    private static void Unwrap(Result result)
    {
        if (result.IsErr)
        {
            throw new InvalidOperationException(result.Error.Message);
        }
    }

    private Result<PluginModule> FindMainModule()
    {
        if (_mainModule is not null)
        {
            return _mainModule;
        }

        if (!Remote.GetMainModule().TryUnwrap(out var main, out var error)
            || !Modules.Find(main.Name).TryUnwrap(out var found, out error))
        {
            return error;
        }

        // Share the module of the list, so the main module and Modules["game.exe"] read the file hash once.
        return _mainModule = found ?? new(main);
    }

    private Address End(IntPtr address, int[] offsets)
    {
        return Unwrap(Follow(address, offsets));
    }

    // Point a span at the value on the stack, because MemoryMarshal.CreateReadOnlySpan doesn't exist on .NET Framework.
    private unsafe Result WriteValue<T>(Address address, T value)
        where T : unmanaged
    {
        return Remote.Write(address, new ReadOnlySpan<byte>(&value, sizeof(T)));
    }
}
