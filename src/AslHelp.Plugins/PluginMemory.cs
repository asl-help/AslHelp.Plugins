using AslHelp.Memory;
using AslHelp.Memory.Remote;
using System;
using System.Collections.Generic;

namespace AslHelp.Plugins;

/// <summary>
///     Provides reads, modules and signature scans of the game process.
/// </summary>
/// <remarks>
///     A read starts at an offset in the main module, at an offset in a module or at an address. Each offset after the start
///     reads a pointer at the location and adds the offset.
///     The memory belongs to 1 game process, so a script gets it again from <see cref="PluginBase.Memory"/> in <c>init {}</c>.
/// </remarks>
public sealed partial class PluginMemory
{
    private readonly Dictionary<string, PluginModule> _modules = [with(StringComparer.OrdinalIgnoreCase)];

    private bool _closed;

    /// <summary>
    ///     Initializes a new instance of the <see cref="PluginMemory"/> class.
    /// </summary>
    /// <param name="remote">The opened memory of the game process, which <see cref="Close"/> disposes.</param>
    internal PluginMemory(RemoteProcessMemory remote)
    {
        Remote = remote;
    }

    // Take the 1st module, because Windows always lists the executable 1st.
    /// <summary>
    ///     Gets the executable of the game process.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     Windows didn't list the modules of the game process or the game process changed.
    /// </exception>
    public PluginModule MainModule => field ??= ListModules() is { Count: > 0 } modules
        ? new(modules[0])
        : throw new InvalidOperationException(SR.MainModuleNotListed);

    /// <summary>
    ///     Gets the opened memory of the game process, which engines and the watchers of the plugin read.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     The game process changed.
    /// </exception>
    internal RemoteProcessMemory Remote => _closed ? throw new InvalidOperationException(SR.MemoryClosed) : field;

    /// <summary>
    ///     Gets a loaded module of the game process.
    /// </summary>
    /// <param name="name">The file name of the module, like <c>game.dll</c>, which matches ignoring case.</param>
    /// <returns>
    ///     The module.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="name"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The module isn't loaded or Windows didn't list the modules of the game process.
    /// </exception>
    public PluginModule GetModule(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        return FindModule(name) ?? throw new InvalidOperationException(SR.FormatModuleNotFound(name));
    }

    /// <summary>
    ///     Reads a value at a pointer path that starts at an offset in the main module.
    /// </summary>
    /// <typeparam name="T">The type of the value, like <see langword="int"/> or <see langword="float"/>.</typeparam>
    /// <param name="baseOffset">The offset from the start of the main module.</param>
    /// <param name="offsets">The offsets of the pointer path.</param>
    /// <returns>
    ///     The value.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     A read failed.
    /// </exception>
    public T Read<T>(long baseOffset, params long[] offsets)
        where T : unmanaged
    {
        return Read<T>(Start(baseOffset), offsets);
    }

    /// <summary>
    ///     Reads a value at a pointer path that starts at an offset in a module.
    /// </summary>
    /// <typeparam name="T">The type of the value, like <see langword="int"/> or <see langword="float"/>.</typeparam>
    /// <param name="module">The file name of the module, like <c>game.dll</c>.</param>
    /// <param name="baseOffset">The offset from the start of the module.</param>
    /// <param name="offsets">The offsets of the pointer path.</param>
    /// <returns>
    ///     The value.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The module isn't loaded or a read failed.
    /// </exception>
    public T Read<T>(string module, long baseOffset, params long[] offsets)
        where T : unmanaged
    {
        return Read<T>(Start(module, baseOffset), offsets);
    }

    /// <summary>
    ///     Reads a value at a pointer path that starts at an address.
    /// </summary>
    /// <typeparam name="T">The type of the value, like <see langword="int"/> or <see langword="float"/>.</typeparam>
    /// <param name="address">The address the path starts at.</param>
    /// <param name="offsets">The offsets of the pointer path.</param>
    /// <returns>
    ///     The value.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     A read failed.
    /// </exception>
    public T Read<T>(IntPtr address, params long[] offsets)
        where T : unmanaged
    {
        return Read<T>(ToAddress(address), offsets);
    }

    /// <summary>
    ///     Reads consecutive values at a pointer path that starts at an offset in the main module.
    /// </summary>
    /// <typeparam name="T">The type of a value, like <see langword="int"/> or <see langword="float"/>.</typeparam>
    /// <param name="length">The number of values.</param>
    /// <param name="baseOffset">The offset from the start of the main module.</param>
    /// <param name="offsets">The offsets of the pointer path.</param>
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
    ///     A read failed.
    /// </exception>
    public T[] ReadArray<T>(int length, long baseOffset, params long[] offsets)
        where T : unmanaged
    {
        return ReadArray<T>(length, Start(baseOffset), offsets);
    }

    /// <summary>
    ///     Reads consecutive values at a pointer path that starts at an offset in a module.
    /// </summary>
    /// <typeparam name="T">The type of a value, like <see langword="int"/> or <see langword="float"/>.</typeparam>
    /// <param name="length">The number of values.</param>
    /// <param name="module">The file name of the module, like <c>game.dll</c>.</param>
    /// <param name="baseOffset">The offset from the start of the module.</param>
    /// <param name="offsets">The offsets of the pointer path.</param>
    /// <returns>
    ///     The values.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="length"/> is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The module isn't loaded or a read failed.
    /// </exception>
    public T[] ReadArray<T>(int length, string module, long baseOffset, params long[] offsets)
        where T : unmanaged
    {
        return ReadArray<T>(length, Start(module, baseOffset), offsets);
    }

    /// <summary>
    ///     Reads consecutive values at a pointer path that starts at an address.
    /// </summary>
    /// <typeparam name="T">The type of a value, like <see langword="int"/> or <see langword="float"/>.</typeparam>
    /// <param name="length">The number of values.</param>
    /// <param name="address">The address the path starts at.</param>
    /// <param name="offsets">The offsets of the pointer path.</param>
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
    ///     A read failed.
    /// </exception>
    public T[] ReadArray<T>(int length, IntPtr address, params long[] offsets)
        where T : unmanaged
    {
        return ReadArray<T>(length, ToAddress(address), offsets);
    }

    /// <summary>
    ///     Reads a pointer at the end of a pointer path that starts at an offset in the main module.
    /// </summary>
    /// <param name="baseOffset">The offset from the start of the main module.</param>
    /// <param name="offsets">The offsets of the pointer path.</param>
    /// <returns>
    ///     The pointer.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     A read failed.
    /// </exception>
    public IntPtr ReadPointer(long baseOffset, params long[] offsets)
    {
        return ReadPointer(Start(baseOffset), offsets);
    }

    /// <summary>
    ///     Reads a pointer at the end of a pointer path that starts at an offset in a module.
    /// </summary>
    /// <param name="module">The file name of the module, like <c>game.dll</c>.</param>
    /// <param name="baseOffset">The offset from the start of the module.</param>
    /// <param name="offsets">The offsets of the pointer path.</param>
    /// <returns>
    ///     The pointer.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The module isn't loaded or a read failed.
    /// </exception>
    public IntPtr ReadPointer(string module, long baseOffset, params long[] offsets)
    {
        return ReadPointer(Start(module, baseOffset), offsets);
    }

    /// <summary>
    ///     Reads a pointer at the end of a pointer path that starts at an address.
    /// </summary>
    /// <param name="address">The address the path starts at.</param>
    /// <param name="offsets">The offsets of the pointer path.</param>
    /// <returns>
    ///     The pointer.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     A read failed.
    /// </exception>
    public IntPtr ReadPointer(IntPtr address, params long[] offsets)
    {
        return ReadPointer(ToAddress(address), offsets);
    }

    /// <summary>
    ///     Follows a pointer path that starts at an offset in the main module.
    /// </summary>
    /// <param name="baseOffset">The offset from the start of the main module.</param>
    /// <param name="offsets">The offsets of the pointer path.</param>
    /// <returns>
    ///     The address at the end of the path, without a read there.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     A read failed.
    /// </exception>
    public IntPtr Deref(long baseOffset, params long[] offsets)
    {
        return Deref(Start(baseOffset), offsets);
    }

    /// <summary>
    ///     Follows a pointer path that starts at an offset in a module.
    /// </summary>
    /// <param name="module">The file name of the module, like <c>game.dll</c>.</param>
    /// <param name="baseOffset">The offset from the start of the module.</param>
    /// <param name="offsets">The offsets of the pointer path.</param>
    /// <returns>
    ///     The address at the end of the path, without a read there.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The module isn't loaded or a read failed.
    /// </exception>
    public IntPtr Deref(string module, long baseOffset, params long[] offsets)
    {
        return Deref(Start(module, baseOffset), offsets);
    }

    /// <summary>
    ///     Follows a pointer path that starts at an address.
    /// </summary>
    /// <param name="address">The address the path starts at.</param>
    /// <param name="offsets">The offsets of the pointer path.</param>
    /// <returns>
    ///     The address at the end of the path, without a read there.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     A read failed.
    /// </exception>
    public IntPtr Deref(IntPtr address, params long[] offsets)
    {
        return Deref(ToAddress(address), offsets);
    }

    /// <summary>
    ///     Reads a UTF-8 string at a pointer path that starts at an offset in the main module.
    /// </summary>
    /// <param name="length">The number of bytes to read. The string ends at the 1st 0 byte in them.</param>
    /// <param name="baseOffset">The offset from the start of the main module.</param>
    /// <param name="offsets">The offsets of the pointer path.</param>
    /// <returns>
    ///     The string.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="length"/> is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     A read failed.
    /// </exception>
    public string ReadString(int length, long baseOffset, params long[] offsets)
    {
        return ReadString(length, StringType.Utf8, Start(baseOffset), offsets);
    }

    /// <summary>
    ///     Reads a UTF-8 string at a pointer path that starts at an offset in a module.
    /// </summary>
    /// <param name="length">The number of bytes to read. The string ends at the 1st 0 byte in them.</param>
    /// <param name="module">The file name of the module, like <c>game.dll</c>.</param>
    /// <param name="baseOffset">The offset from the start of the module.</param>
    /// <param name="offsets">The offsets of the pointer path.</param>
    /// <returns>
    ///     The string.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="length"/> is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The module isn't loaded or a read failed.
    /// </exception>
    public string ReadString(int length, string module, long baseOffset, params long[] offsets)
    {
        return ReadString(length, StringType.Utf8, Start(module, baseOffset), offsets);
    }

    /// <summary>
    ///     Reads a UTF-8 string at a pointer path that starts at an address.
    /// </summary>
    /// <param name="length">The number of bytes to read. The string ends at the 1st 0 byte in them.</param>
    /// <param name="address">The address the path starts at.</param>
    /// <param name="offsets">The offsets of the pointer path.</param>
    /// <returns>
    ///     The string.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="length"/> is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     A read failed.
    /// </exception>
    public string ReadString(int length, IntPtr address, params long[] offsets)
    {
        return ReadString(length, StringType.Utf8, ToAddress(address), offsets);
    }

    /// <summary>
    ///     Reads a UTF-16 string at a pointer path that starts at an offset in the main module.
    /// </summary>
    /// <param name="length">The number of chars to read. The string ends at the 1st 0 char in them.</param>
    /// <param name="baseOffset">The offset from the start of the main module.</param>
    /// <param name="offsets">The offsets of the pointer path.</param>
    /// <returns>
    ///     The string.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="length"/> is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     A read failed.
    /// </exception>
    public string ReadStringUtf16(int length, long baseOffset, params long[] offsets)
    {
        return ReadString(length, StringType.Utf16, Start(baseOffset), offsets);
    }

    /// <summary>
    ///     Reads a UTF-16 string at a pointer path that starts at an offset in a module.
    /// </summary>
    /// <param name="length">The number of chars to read. The string ends at the 1st 0 char in them.</param>
    /// <param name="module">The file name of the module, like <c>game.dll</c>.</param>
    /// <param name="baseOffset">The offset from the start of the module.</param>
    /// <param name="offsets">The offsets of the pointer path.</param>
    /// <returns>
    ///     The string.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="length"/> is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The module isn't loaded or a read failed.
    /// </exception>
    public string ReadStringUtf16(int length, string module, long baseOffset, params long[] offsets)
    {
        return ReadString(length, StringType.Utf16, Start(module, baseOffset), offsets);
    }

    /// <summary>
    ///     Reads a UTF-16 string at a pointer path that starts at an address.
    /// </summary>
    /// <param name="length">The number of chars to read. The string ends at the 1st 0 char in them.</param>
    /// <param name="address">The address the path starts at.</param>
    /// <param name="offsets">The offsets of the pointer path.</param>
    /// <returns>
    ///     The string.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="length"/> is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     A read failed.
    /// </exception>
    public string ReadStringUtf16(int length, IntPtr address, params long[] offsets)
    {
        return ReadString(length, StringType.Utf16, ToAddress(address), offsets);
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
        if (_modules.TryGetValue(name, out var found))
        {
            return found;
        }

        // List the modules again on a miss, because a game can load a module after init {} started.
        foreach (var module in ListModules())
        {
            if (string.Equals(module.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                found = new(module);
                _modules[name] = found;

                return found;
            }
        }

        return null;
    }

    /// <summary>
    ///     Closes the memory of the game process. Every later read throws.
    /// </summary>
    internal void Close()
    {
        Remote.Dispose();
        _closed = true;
    }

    /// <summary>
    ///     Gets the start of a pointer path at an offset in the main module.
    /// </summary>
    /// <param name="baseOffset">The offset from the start of the main module.</param>
    /// <returns>
    ///     The address.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     Windows didn't list the modules of the game process.
    /// </exception>
    internal Address Start(long baseOffset)
    {
        return MainModule.Range.Start + baseOffset;
    }

    /// <summary>
    ///     Gets the start of a pointer path at an offset in a module.
    /// </summary>
    /// <param name="module">The file name of the module.</param>
    /// <param name="baseOffset">The offset from the start of the module.</param>
    /// <returns>
    ///     The address.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The module isn't loaded or Windows didn't list the modules of the game process.
    /// </exception>
    internal Address Start(string module, long baseOffset)
    {
        return GetModule(module).Range.Start + baseOffset;
    }

    /// <summary>
    ///     Converts an address of a script to an address of the memory.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <returns>
    ///     The address as an unsigned number, so an address above 2 GB in a 32-bit process stays positive.
    /// </returns>
    internal static Address ToAddress(IntPtr address)
    {
        return new(unchecked((nuint)(nint)address));
    }

    /// <summary>
    ///     Converts an address of the memory to an address of a script.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <returns>
    ///     The address.
    /// </returns>
    internal static IntPtr ToIntPtr(Address address)
    {
        return unchecked((nint)address.Value);
    }

    private static T Unwrap<T>(Result<T> result)
    {
        return result.TryUnwrap(out var value, out var error) ? value : throw new InvalidOperationException(error.Message);
    }

    private T Read<T>(Address start, long[] offsets)
        where T : unmanaged
    {
        return Unwrap(Remote.Read<T>(Unwrap(Remote.Deref(start, offsets))));
    }

    private T[] ReadArray<T>(int length, Address start, long[] offsets)
        where T : unmanaged
    {
        return Unwrap(Remote.ReadArray<T>(Unwrap(Remote.Deref(start, offsets)), length));
    }

    private IntPtr ReadPointer(Address start, long[] offsets)
    {
        return ToIntPtr(Unwrap(Remote.ReadPointer(Unwrap(Remote.Deref(start, offsets)))));
    }

    private IntPtr Deref(Address start, long[] offsets)
    {
        return ToIntPtr(Unwrap(Remote.Deref(start, offsets)));
    }

    private string ReadString(int length, StringType type, Address start, long[] offsets)
    {
        return Unwrap(Remote.ReadString(Unwrap(Remote.Deref(start, offsets)), length, type));
    }

    private IReadOnlyList<MemoryModule> ListModules()
    {
        return Unwrap(Remote.GetModules());
    }
}
