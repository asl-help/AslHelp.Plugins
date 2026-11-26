using AslHelp.Memory;
using AslHelp.Memory.Remote;
using AslHelp.Plugins.Errors;
using LiveSplit.ComponentUtil;
using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace AslHelp.Plugins;

/// <summary>
///     Provides reads, modules and signature scans of the game process.
/// </summary>
/// <remarks>
///     A read takes an address or a LiveSplit <see cref="DeepPointer"/>, like <c>new DeepPointer("game.dll", 0x1234, 0x10)</c>.
///     The memory belongs to 1 game process, so a script gets it again from <see cref="PluginBase.Memory"/> in <c>init {}</c>.
/// </remarks>
public sealed partial class PluginMemory
{
    private readonly Dictionary<string, PluginModule> _modules = [with(StringComparer.OrdinalIgnoreCase)];

    private readonly Process _process;

    private bool _closed;

    /// <summary>
    ///     Initializes a new instance of the <see cref="PluginMemory"/> class.
    /// </summary>
    /// <param name="remote">The opened memory of the game process, which <see cref="Close"/> disposes.</param>
    /// <param name="process">The game process, which a <see cref="DeepPointer"/> resolves in.</param>
    internal PluginMemory(RemoteProcessMemory remote, Process process)
    {
        Remote = remote;
        _process = process;
    }

    /// <summary>
    ///     Gets the executable of the game process.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     Windows didn't list the modules of the game process or the game process changed.
    /// </exception>
    public PluginModule MainModule => field ??= new(Unwrap(Remote.GetMainModule()));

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
    ///     Reads a value at the end of a pointer path.
    /// </summary>
    /// <typeparam name="T">The type of the value, like <see langword="int"/> or <see langword="float"/>.</typeparam>
    /// <param name="deepPointer">The pointer path.</param>
    /// <returns>
    ///     The value.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="deepPointer"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The pointer path doesn't resolve or the read failed.
    /// </exception>
    public T Read<T>(DeepPointer deepPointer)
        where T : unmanaged
    {
        return Unwrap(Remote.Read<T>(Start(deepPointer)));
    }

    /// <summary>
    ///     Reads a value at an address.
    /// </summary>
    /// <typeparam name="T">The type of the value, like <see langword="int"/> or <see langword="float"/>.</typeparam>
    /// <param name="address">The address.</param>
    /// <returns>
    ///     The value.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     The read failed.
    /// </exception>
    public T Read<T>(IntPtr address)
        where T : unmanaged
    {
        return Unwrap(Remote.Read<T>((Address)address));
    }

    /// <summary>
    ///     Reads consecutive values at the end of a pointer path.
    /// </summary>
    /// <typeparam name="T">The type of a value, like <see langword="int"/> or <see langword="float"/>.</typeparam>
    /// <param name="deepPointer">The pointer path.</param>
    /// <param name="length">The number of values.</param>
    /// <returns>
    ///     The values.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="deepPointer"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="length"/> is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The pointer path doesn't resolve or the read failed.
    /// </exception>
    public T[] ReadArray<T>(DeepPointer deepPointer, int length)
        where T : unmanaged
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);

        return Unwrap(Remote.ReadArray<T>(Start(deepPointer), length));
    }

    /// <summary>
    ///     Reads consecutive values at an address.
    /// </summary>
    /// <typeparam name="T">The type of a value, like <see langword="int"/> or <see langword="float"/>.</typeparam>
    /// <param name="address">The address.</param>
    /// <param name="length">The number of values.</param>
    /// <returns>
    ///     The values.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="length"/> is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The read failed.
    /// </exception>
    public T[] ReadArray<T>(IntPtr address, int length)
        where T : unmanaged
    {
        return Unwrap(Remote.ReadArray<T>((Address)address, length));
    }

    /// <summary>
    ///     Reads a pointer at the end of a pointer path.
    /// </summary>
    /// <param name="deepPointer">The pointer path.</param>
    /// <returns>
    ///     The pointer.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="deepPointer"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The pointer path doesn't resolve or the read failed.
    /// </exception>
    public IntPtr ReadPointer(DeepPointer deepPointer)
    {
        return (IntPtr)Unwrap(Remote.ReadPointer(Start(deepPointer)));
    }

    /// <summary>
    ///     Reads a pointer at an address.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <returns>
    ///     The pointer.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     The read failed.
    /// </exception>
    public IntPtr ReadPointer(IntPtr address)
    {
        return (IntPtr)Unwrap(Remote.ReadPointer((Address)address));
    }

    /// <summary>
    ///     Reads a string at the end of a pointer path.
    /// </summary>
    /// <param name="deepPointer">The pointer path.</param>
    /// <param name="type">The encoding of the string.</param>
    /// <param name="length">
    ///     The number of units of the encoding to read, bytes for ASCII and UTF8 and chars for UTF16. AutoDetect counts in the unit of
    ///     the encoding it picks. The string ends at the 1st 0 in them.
    /// </param>
    /// <returns>
    ///     The string.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="deepPointer"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="type"/> isn't a value of <see cref="ReadStringType"/> or <paramref name="length"/> is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The pointer path doesn't resolve or the read failed.
    /// </exception>
    public string ReadString(DeepPointer deepPointer, ReadStringType type, int length)
    {
        var stringType = ToStringType(type);
        ArgumentOutOfRangeException.ThrowIfNegative(length);

        return Unwrap(Remote.ReadString(Start(deepPointer), length, stringType));
    }

    /// <summary>
    ///     Reads a string at an address.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <param name="type">The encoding of the string.</param>
    /// <param name="length">
    ///     The number of units of the encoding to read, bytes for ASCII and UTF8 and chars for UTF16. AutoDetect counts in the unit of
    ///     the encoding it picks. The string ends at the 1st 0 in them.
    /// </param>
    /// <returns>
    ///     The string.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="type"/> isn't a value of <see cref="ReadStringType"/> or <paramref name="length"/> is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The read failed.
    /// </exception>
    public string ReadString(IntPtr address, ReadStringType type, int length)
    {
        return Unwrap(Remote.ReadString((Address)address, length, ToStringType(type)));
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
    ///     Resolves a pointer path in the game process through <c>DerefOffsets</c> of LiveSplit.
    /// </summary>
    /// <param name="deepPointer">The pointer path.</param>
    /// <returns>
    ///     The address at the end of the path or a failure when a pointer on the way is null or the module isn't loaded.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="deepPointer"/> is <see langword="null"/>.
    /// </exception>
    internal Result<Address> Resolve(DeepPointer deepPointer)
    {
        ArgumentNullException.ThrowIfNull(deepPointer);

        return deepPointer.DerefOffsets(_process, out var address) ? (Address)address : PointerError.Unresolved();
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

    private static T Unwrap<T>(Result<T> result)
    {
        return result.TryUnwrap(out var value, out var error) ? value : throw new InvalidOperationException(error.Message);
    }

    private IReadOnlyList<MemoryModule> ListModules()
    {
        return Unwrap(Remote.GetModules());
    }

    private Address Start(DeepPointer deepPointer)
    {
        return Unwrap(Resolve(deepPointer));
    }
}
