using AslHelp.Memory;
using LiveSplit.ComponentUtil;
using System;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace AslHelp.Plugins;

public sealed partial class PluginMemory
{
    /// <summary>
    ///     Reads a value like <see cref="Read{T}(long, int[])"/>, but returns <see langword="false"/> instead of throwing when the
    ///     game, the module, a pointer on the path or the read fails.
    /// </summary>
    /// <remarks>
    ///     The path starts in the main module. A wrong argument still throws, like a null array of offsets.
    /// </remarks>
    /// <typeparam name="T">The type of the value, like <see langword="int"/> or <see langword="float"/>.</typeparam>
    /// <param name="value">The value. The default of <typeparamref name="T"/> when the read failed.</param>
    /// <param name="baseOffset">The offset of the start from the base of the main module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <returns>
    ///     <see langword="true"/> when the read worked.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>.
    /// </exception>
    public bool TryRead<T>(out T value, long baseOffset, params int[] offsets)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(offsets);
        ThrowIfPointer<T>();

        if (!TryStart(null, baseOffset, out var start))
        {
            value = default;

            return false;
        }

        return TryRead(out value, start, offsets);
    }

    /// <inheritdoc cref="TryRead{T}(out T, long, int[])"/>
    /// <remarks>
    ///     The path starts in a module. A wrong argument still throws, like a null array of offsets.
    /// </remarks>
    /// <param name="value">The value. The default of <typeparamref name="T"/> when the read failed.</param>
    /// <param name="module">The file name of the module, like <c>game.dll</c>, which matches ignoring case.</param>
    /// <param name="baseOffset">The offset of the start from the base of the module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>.
    /// </exception>
    public bool TryRead<T>(out T value, string module, long baseOffset, params int[] offsets)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(module);
        ArgumentNullException.ThrowIfNull(offsets);
        ThrowIfPointer<T>();

        if (!TryStart(module, baseOffset, out var start))
        {
            value = default;

            return false;
        }

        return TryRead(out value, start, offsets);
    }

    /// <inheritdoc cref="TryRead{T}(out T, long, int[])"/>
    /// <remarks>
    ///     The path starts in a module. A wrong argument still throws, like a null array of offsets.
    /// </remarks>
    /// <param name="value">The value. The default of <typeparamref name="T"/> when the read failed.</param>
    /// <param name="module">The module, like <see cref="MainModule"/>.</param>
    /// <param name="baseOffset">The offset of the start from the base of the module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>.
    /// </exception>
    public bool TryRead<T>(out T value, PluginModule module, long baseOffset, params int[] offsets)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(module);
        ArgumentNullException.ThrowIfNull(offsets);
        ThrowIfPointer<T>();

        return TryRead(out value, Start(module, baseOffset), offsets);
    }

    /// <inheritdoc cref="TryRead{T}(out T, long, int[])"/>
    /// <remarks>
    ///     The path starts at an address. A wrong argument still throws, like a null array of offsets.
    /// </remarks>
    /// <param name="value">The value. The default of <typeparamref name="T"/> when the read failed.</param>
    /// <param name="address">The address of the start.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>.
    /// </exception>
    public bool TryRead<T>(out T value, IntPtr address, params int[] offsets)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(offsets);
        ThrowIfPointer<T>();

        if (TryEnd(address, offsets, out var end) && Remote.Read<T>(end).TryUnwrap(out value, out _))
        {
            return true;
        }

        value = default;

        return false;
    }

    /// <summary>
    ///     Reads consecutive values like <see cref="ReadArray{T}(int, long, int[])"/>, but returns <see langword="false"/> instead of throwing when the
    ///     game, the module, a pointer on the path or the read fails.
    /// </summary>
    /// <remarks>
    ///     The path starts in the main module. A wrong argument still throws, like a negative length.
    /// </remarks>
    /// <typeparam name="T">The type of the value, like <see langword="int"/> or <see langword="float"/>.</typeparam>
    /// <param name="values">The values. <see langword="null"/> when the read failed.</param>
    /// <param name="length">The number of values.</param>
    /// <param name="baseOffset">The offset of the start from the base of the main module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <returns>
    ///     <see langword="true"/> when the read worked.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="length"/> is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>.
    /// </exception>
    public bool TryReadArray<T>([NotNullWhen(true)] out T[]? values, int length, long baseOffset, params int[] offsets)
        where T : unmanaged
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentNullException.ThrowIfNull(offsets);
        ThrowIfPointer<T>();

        if (!TryStart(null, baseOffset, out var start))
        {
            values = null;

            return false;
        }

        return TryReadArray(out values, length, start, offsets);
    }

    /// <inheritdoc cref="TryReadArray{T}(out T[], int, long, int[])"/>
    /// <remarks>
    ///     The path starts in a module. A wrong argument still throws, like a negative length.
    /// </remarks>
    /// <param name="values">The values. <see langword="null"/> when the read failed.</param>
    /// <param name="length">The number of values.</param>
    /// <param name="module">The file name of the module, like <c>game.dll</c>, which matches ignoring case.</param>
    /// <param name="baseOffset">The offset of the start from the base of the module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="length"/> is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>.
    /// </exception>
    public bool TryReadArray<T>([NotNullWhen(true)] out T[]? values, int length, string module, long baseOffset, params int[] offsets)
        where T : unmanaged
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentNullException.ThrowIfNull(module);
        ArgumentNullException.ThrowIfNull(offsets);
        ThrowIfPointer<T>();

        if (!TryStart(module, baseOffset, out var start))
        {
            values = null;

            return false;
        }

        return TryReadArray(out values, length, start, offsets);
    }

    /// <inheritdoc cref="TryReadArray{T}(out T[], int, long, int[])"/>
    /// <remarks>
    ///     The path starts in a module. A wrong argument still throws, like a negative length.
    /// </remarks>
    /// <param name="values">The values. <see langword="null"/> when the read failed.</param>
    /// <param name="length">The number of values.</param>
    /// <param name="module">The module, like <see cref="MainModule"/>.</param>
    /// <param name="baseOffset">The offset of the start from the base of the module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="length"/> is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>.
    /// </exception>
    public bool TryReadArray<T>([NotNullWhen(true)] out T[]? values, int length, PluginModule module, long baseOffset, params int[] offsets)
        where T : unmanaged
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentNullException.ThrowIfNull(module);
        ArgumentNullException.ThrowIfNull(offsets);
        ThrowIfPointer<T>();

        return TryReadArray(out values, length, Start(module, baseOffset), offsets);
    }

    /// <inheritdoc cref="TryReadArray{T}(out T[], int, long, int[])"/>
    /// <remarks>
    ///     The path starts at an address. A wrong argument still throws, like a negative length.
    /// </remarks>
    /// <param name="values">The values. <see langword="null"/> when the read failed.</param>
    /// <param name="length">The number of values.</param>
    /// <param name="address">The address of the start.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="length"/> is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>.
    /// </exception>
    public bool TryReadArray<T>([NotNullWhen(true)] out T[]? values, int length, IntPtr address, params int[] offsets)
        where T : unmanaged
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentNullException.ThrowIfNull(offsets);
        ThrowIfPointer<T>();

        if (TryEnd(address, offsets, out var end) && Remote.ReadArray<T>(end, length).TryUnwrap(out values, out _))
        {
            return true;
        }

        values = null;

        return false;
    }

    /// <summary>
    ///     Reads the pointer at the end of a pointer path like <see cref="ReadPointer(long, int[])"/>, but returns <see langword="false"/> instead of throwing when the
    ///     game, the module, a pointer on the path or the read fails.
    /// </summary>
    /// <remarks>
    ///     The path starts in the main module. A wrong argument still throws, like a null array of offsets.
    /// </remarks>
    /// <param name="target">The pointer at the end of the path. <see cref="IntPtr.Zero"/> when the read failed.</param>
    /// <param name="baseOffset">The offset of the start from the base of the main module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <returns>
    ///     <see langword="true"/> when the read worked.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    public bool TryReadPointer(out IntPtr target, long baseOffset, params int[] offsets)
    {
        ArgumentNullException.ThrowIfNull(offsets);

        if (!TryStart(null, baseOffset, out var start))
        {
            target = IntPtr.Zero;

            return false;
        }

        return TryReadPointer(out target, start, offsets);
    }

    /// <inheritdoc cref="TryReadPointer(out IntPtr, long, int[])"/>
    /// <remarks>
    ///     The path starts in a module. A wrong argument still throws, like a null array of offsets.
    /// </remarks>
    /// <param name="target">The pointer at the end of the path. <see cref="IntPtr.Zero"/> when the read failed.</param>
    /// <param name="module">The file name of the module, like <c>game.dll</c>, which matches ignoring case.</param>
    /// <param name="baseOffset">The offset of the start from the base of the module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    public bool TryReadPointer(out IntPtr target, string module, long baseOffset, params int[] offsets)
    {
        ArgumentNullException.ThrowIfNull(module);
        ArgumentNullException.ThrowIfNull(offsets);

        if (!TryStart(module, baseOffset, out var start))
        {
            target = IntPtr.Zero;

            return false;
        }

        return TryReadPointer(out target, start, offsets);
    }

    /// <inheritdoc cref="TryReadPointer(out IntPtr, long, int[])"/>
    /// <remarks>
    ///     The path starts in a module. A wrong argument still throws, like a null array of offsets.
    /// </remarks>
    /// <param name="target">The pointer at the end of the path. <see cref="IntPtr.Zero"/> when the read failed.</param>
    /// <param name="module">The module, like <see cref="MainModule"/>.</param>
    /// <param name="baseOffset">The offset of the start from the base of the module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    public bool TryReadPointer(out IntPtr target, PluginModule module, long baseOffset, params int[] offsets)
    {
        ArgumentNullException.ThrowIfNull(module);
        ArgumentNullException.ThrowIfNull(offsets);

        return TryReadPointer(out target, Start(module, baseOffset), offsets);
    }

    /// <inheritdoc cref="TryReadPointer(out IntPtr, long, int[])"/>
    /// <remarks>
    ///     The path starts at an address. A wrong argument still throws, like a null array of offsets.
    /// </remarks>
    /// <param name="target">The pointer at the end of the path. <see cref="IntPtr.Zero"/> when the read failed.</param>
    /// <param name="address">The address of the start.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    public bool TryReadPointer(out IntPtr target, IntPtr address, params int[] offsets)
    {
        ArgumentNullException.ThrowIfNull(offsets);

        if (TryEnd(address, offsets, out var end) && Remote.ReadPointer(end).TryUnwrap(out var read, out _))
        {
            target = (IntPtr)read;

            return true;
        }

        target = IntPtr.Zero;

        return false;
    }

    /// <summary>
    ///     Follows a pointer path like <see cref="Deref(long, int[])"/>, but returns <see langword="false"/> instead of throwing when the
    ///     game, the module, a pointer on the path or the path fails.
    /// </summary>
    /// <remarks>
    ///     The path starts in the main module. A wrong argument still throws, like a null array of offsets.
    /// </remarks>
    /// <param name="end">The address at the end of the path. <see cref="IntPtr.Zero"/> when the path failed.</param>
    /// <param name="baseOffset">The offset of the start from the base of the main module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <returns>
    ///     <see langword="true"/> when the path worked.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    public bool TryDeref(out IntPtr end, long baseOffset, params int[] offsets)
    {
        ArgumentNullException.ThrowIfNull(offsets);

        if (!TryStart(null, baseOffset, out var start))
        {
            end = IntPtr.Zero;

            return false;
        }

        return TryDeref(out end, start, offsets);
    }

    /// <inheritdoc cref="TryDeref(out IntPtr, long, int[])"/>
    /// <remarks>
    ///     The path starts in a module. A wrong argument still throws, like a null array of offsets.
    /// </remarks>
    /// <param name="end">The address at the end of the path. <see cref="IntPtr.Zero"/> when the path failed.</param>
    /// <param name="module">The file name of the module, like <c>game.dll</c>, which matches ignoring case.</param>
    /// <param name="baseOffset">The offset of the start from the base of the module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    public bool TryDeref(out IntPtr end, string module, long baseOffset, params int[] offsets)
    {
        ArgumentNullException.ThrowIfNull(module);
        ArgumentNullException.ThrowIfNull(offsets);

        if (!TryStart(module, baseOffset, out var start))
        {
            end = IntPtr.Zero;

            return false;
        }

        return TryDeref(out end, start, offsets);
    }

    /// <inheritdoc cref="TryDeref(out IntPtr, long, int[])"/>
    /// <remarks>
    ///     The path starts in a module. A wrong argument still throws, like a null array of offsets.
    /// </remarks>
    /// <param name="end">The address at the end of the path. <see cref="IntPtr.Zero"/> when the path failed.</param>
    /// <param name="module">The module, like <see cref="MainModule"/>.</param>
    /// <param name="baseOffset">The offset of the start from the base of the module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    public bool TryDeref(out IntPtr end, PluginModule module, long baseOffset, params int[] offsets)
    {
        ArgumentNullException.ThrowIfNull(module);
        ArgumentNullException.ThrowIfNull(offsets);

        return TryDeref(out end, Start(module, baseOffset), offsets);
    }

    /// <inheritdoc cref="TryDeref(out IntPtr, long, int[])"/>
    /// <remarks>
    ///     The path starts at an address. A wrong argument still throws, like a null array of offsets.
    /// </remarks>
    /// <param name="end">The address at the end of the path. <see cref="IntPtr.Zero"/> when the path failed.</param>
    /// <param name="address">The address of the start.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    public bool TryDeref(out IntPtr end, IntPtr address, params int[] offsets)
    {
        ArgumentNullException.ThrowIfNull(offsets);

        if (TryEnd(address, offsets, out var last))
        {
            end = (IntPtr)last;

            return true;
        }

        end = IntPtr.Zero;

        return false;
    }

    /// <summary>
    ///     Reads a string like <see cref="ReadString(int, ReadStringType, long, int[])"/>, but returns <see langword="false"/> instead of throwing when the
    ///     game, the module, a pointer on the path or the read fails.
    /// </summary>
    /// <remarks>
    ///     The path starts in the main module. A wrong argument still throws, like a negative length.
    /// </remarks>
    /// <param name="value">The string. <see langword="null"/> when the read failed.</param>
    /// <param name="length">The number of units of the encoding to read, like the length of <see cref="ReadString(int, ReadStringType, long, int[])"/>.</param>
    /// <param name="type">The encoding of the string.</param>
    /// <param name="baseOffset">The offset of the start from the base of the main module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <returns>
    ///     <see langword="true"/> when the read worked.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="type"/> isn't a value of <see cref="ReadStringType"/> or <paramref name="length"/> is negative.
    /// </exception>
    public bool TryReadString([NotNullWhen(true)] out string? value, int length, ReadStringType type, long baseOffset, params int[] offsets)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        _ = ToStringType(type);
        ArgumentNullException.ThrowIfNull(offsets);

        if (!TryStart(null, baseOffset, out var start))
        {
            value = null;

            return false;
        }

        return TryReadString(out value, length, type, start, offsets);
    }

    /// <inheritdoc cref="TryReadString(out string, int, ReadStringType, long, int[])"/>
    /// <remarks>
    ///     The path starts in a module. A wrong argument still throws, like a negative length.
    /// </remarks>
    /// <param name="value">The string. <see langword="null"/> when the read failed.</param>
    /// <param name="length">The number of units of the encoding to read, like the length of <see cref="ReadString(int, ReadStringType, long, int[])"/>.</param>
    /// <param name="type">The encoding of the string.</param>
    /// <param name="module">The file name of the module, like <c>game.dll</c>, which matches ignoring case.</param>
    /// <param name="baseOffset">The offset of the start from the base of the module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="type"/> isn't a value of <see cref="ReadStringType"/> or <paramref name="length"/> is negative.
    /// </exception>
    public bool TryReadString([NotNullWhen(true)] out string? value, int length, ReadStringType type, string module, long baseOffset, params int[] offsets)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        _ = ToStringType(type);
        ArgumentNullException.ThrowIfNull(module);
        ArgumentNullException.ThrowIfNull(offsets);

        if (!TryStart(module, baseOffset, out var start))
        {
            value = null;

            return false;
        }

        return TryReadString(out value, length, type, start, offsets);
    }

    /// <inheritdoc cref="TryReadString(out string, int, ReadStringType, long, int[])"/>
    /// <remarks>
    ///     The path starts in a module. A wrong argument still throws, like a negative length.
    /// </remarks>
    /// <param name="value">The string. <see langword="null"/> when the read failed.</param>
    /// <param name="length">The number of units of the encoding to read, like the length of <see cref="ReadString(int, ReadStringType, long, int[])"/>.</param>
    /// <param name="type">The encoding of the string.</param>
    /// <param name="module">The module, like <see cref="MainModule"/>.</param>
    /// <param name="baseOffset">The offset of the start from the base of the module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="type"/> isn't a value of <see cref="ReadStringType"/> or <paramref name="length"/> is negative.
    /// </exception>
    public bool TryReadString([NotNullWhen(true)] out string? value, int length, ReadStringType type, PluginModule module, long baseOffset, params int[] offsets)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        _ = ToStringType(type);
        ArgumentNullException.ThrowIfNull(module);
        ArgumentNullException.ThrowIfNull(offsets);

        return TryReadString(out value, length, type, Start(module, baseOffset), offsets);
    }

    /// <inheritdoc cref="TryReadString(out string, int, ReadStringType, long, int[])"/>
    /// <remarks>
    ///     The path starts at an address. A wrong argument still throws, like a negative length.
    /// </remarks>
    /// <param name="value">The string. <see langword="null"/> when the read failed.</param>
    /// <param name="length">The number of units of the encoding to read, like the length of <see cref="ReadString(int, ReadStringType, long, int[])"/>.</param>
    /// <param name="type">The encoding of the string.</param>
    /// <param name="address">The address of the start.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="type"/> isn't a value of <see cref="ReadStringType"/> or <paramref name="length"/> is negative.
    /// </exception>
    public bool TryReadString([NotNullWhen(true)] out string? value, int length, ReadStringType type, IntPtr address, params int[] offsets)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        var stringType = ToStringType(type);
        ArgumentNullException.ThrowIfNull(offsets);

        if (TryEnd(address, offsets, out var end) && Remote.ReadFixedString(end, stringType, length).TryUnwrap(out value, out _))
        {
            return true;
        }

        value = null;

        return false;
    }

    /// <summary>
    ///     Writes a value like <see cref="Write{T}(T, long, int[])"/>, but returns <see langword="false"/> instead of throwing when the
    ///     game, the module, a pointer on the path or the write fails.
    /// </summary>
    /// <remarks>
    ///     The path starts in the main module. A wrong argument still throws, like a null array of offsets.
    /// </remarks>
    /// <typeparam name="T">The type of the value, like <see langword="int"/> or <see langword="float"/>.</typeparam>
    /// <param name="value">The value.</param>
    /// <param name="baseOffset">The offset of the start from the base of the main module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <returns>
    ///     <see langword="true"/> when the write worked.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>.
    /// </exception>
    public bool TryWrite<T>(T value, long baseOffset, params int[] offsets)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(offsets);
        ThrowIfPointer<T>();

        if (!TryStart(null, baseOffset, out var start))
        {
            return false;
        }

        return TryWrite(value, start, offsets);
    }

    /// <inheritdoc cref="TryWrite{T}(T, long, int[])"/>
    /// <remarks>
    ///     The path starts in a module. A wrong argument still throws, like a null array of offsets.
    /// </remarks>
    /// <param name="value">The value.</param>
    /// <param name="module">The file name of the module, like <c>game.dll</c>, which matches ignoring case.</param>
    /// <param name="baseOffset">The offset of the start from the base of the module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>.
    /// </exception>
    public bool TryWrite<T>(T value, string module, long baseOffset, params int[] offsets)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(module);
        ArgumentNullException.ThrowIfNull(offsets);
        ThrowIfPointer<T>();

        if (!TryStart(module, baseOffset, out var start))
        {
            return false;
        }

        return TryWrite(value, start, offsets);
    }

    /// <inheritdoc cref="TryWrite{T}(T, long, int[])"/>
    /// <remarks>
    ///     The path starts in a module. A wrong argument still throws, like a null array of offsets.
    /// </remarks>
    /// <param name="value">The value.</param>
    /// <param name="module">The module, like <see cref="MainModule"/>.</param>
    /// <param name="baseOffset">The offset of the start from the base of the module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>.
    /// </exception>
    public bool TryWrite<T>(T value, PluginModule module, long baseOffset, params int[] offsets)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(module);
        ArgumentNullException.ThrowIfNull(offsets);
        ThrowIfPointer<T>();

        return TryWrite(value, Start(module, baseOffset), offsets);
    }

    /// <inheritdoc cref="TryWrite{T}(T, long, int[])"/>
    /// <remarks>
    ///     The path starts at an address. A wrong argument still throws, like a null array of offsets.
    /// </remarks>
    /// <param name="value">The value.</param>
    /// <param name="address">The address of the start.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>.
    /// </exception>
    public bool TryWrite<T>(T value, IntPtr address, params int[] offsets)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(offsets);
        ThrowIfPointer<T>();

        return TryEnd(address, offsets, out var end) && WriteValue(end, value).IsOk;
    }

    /// <summary>
    ///     Writes consecutive values like <see cref="WriteArray{T}(T[], long, int[])"/>, but returns <see langword="false"/> instead of throwing when the
    ///     game, the module, a pointer on the path or the write fails.
    /// </summary>
    /// <remarks>
    ///     The path starts in the main module. A wrong argument still throws, like a null array of offsets.
    /// </remarks>
    /// <typeparam name="T">The type of the value, like <see langword="int"/> or <see langword="float"/>.</typeparam>
    /// <param name="values">The values.</param>
    /// <param name="baseOffset">The offset of the start from the base of the main module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <returns>
    ///     <see langword="true"/> when the write worked.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="values"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>.
    /// </exception>
    public bool TryWriteArray<T>(T[] values, long baseOffset, params int[] offsets)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(offsets);
        ThrowIfPointer<T>();

        if (!TryStart(null, baseOffset, out var start))
        {
            return false;
        }

        return TryWriteArray(values, start, offsets);
    }

    /// <inheritdoc cref="TryWriteArray{T}(T[], long, int[])"/>
    /// <remarks>
    ///     The path starts in a module. A wrong argument still throws, like a null array of offsets.
    /// </remarks>
    /// <param name="values">The values.</param>
    /// <param name="module">The file name of the module, like <c>game.dll</c>, which matches ignoring case.</param>
    /// <param name="baseOffset">The offset of the start from the base of the module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="values"/>, <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>.
    /// </exception>
    public bool TryWriteArray<T>(T[] values, string module, long baseOffset, params int[] offsets)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(module);
        ArgumentNullException.ThrowIfNull(offsets);
        ThrowIfPointer<T>();

        if (!TryStart(module, baseOffset, out var start))
        {
            return false;
        }

        return TryWriteArray(values, start, offsets);
    }

    /// <inheritdoc cref="TryWriteArray{T}(T[], long, int[])"/>
    /// <remarks>
    ///     The path starts in a module. A wrong argument still throws, like a null array of offsets.
    /// </remarks>
    /// <param name="values">The values.</param>
    /// <param name="module">The module, like <see cref="MainModule"/>.</param>
    /// <param name="baseOffset">The offset of the start from the base of the module.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="values"/>, <paramref name="module"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>.
    /// </exception>
    public bool TryWriteArray<T>(T[] values, PluginModule module, long baseOffset, params int[] offsets)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(module);
        ArgumentNullException.ThrowIfNull(offsets);
        ThrowIfPointer<T>();

        return TryWriteArray(values, Start(module, baseOffset), offsets);
    }

    /// <inheritdoc cref="TryWriteArray{T}(T[], long, int[])"/>
    /// <remarks>
    ///     The path starts at an address. A wrong argument still throws, like a null array of offsets.
    /// </remarks>
    /// <param name="values">The values.</param>
    /// <param name="address">The address of the start.</param>
    /// <param name="offsets">The offset to add after each pointer read.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="values"/> or <paramref name="offsets"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="T"/> is <see cref="IntPtr"/>, <see cref="UIntPtr"/> or <see cref="Address"/>.
    /// </exception>
    public bool TryWriteArray<T>(T[] values, IntPtr address, params int[] offsets)
        where T : unmanaged
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(offsets);
        ThrowIfPointer<T>();

        return TryEnd(address, offsets, out var end) && Remote.Write(end, MemoryMarshal.AsBytes(values.AsSpan())).IsOk;
    }

    // Find the start of a path in a module or in the main module for null. Return false instead of throwing.
    private bool TryStart(string? module, long baseOffset, out IntPtr start)
    {
        if (!TryFindModule(module, out var found))
        {
            start = IntPtr.Zero;

            return false;
        }

        start = Start(found, baseOffset);

        return true;
    }

    // Find a module or the main module for null. Return false instead of throwing, also once the game process changed.
    private bool TryFindModule(string? name, [NotNullWhen(true)] out PluginModule? module)
    {
        module = null;

        return !IsClosed
            && (name is null ? FindMainModule().TryUnwrap(out module, out _) : Modules.Find(name).TryUnwrap(out module, out _) && module is not null);
    }

    // Follow a path and return false instead of throwing, also once the game process changed.
    private bool TryEnd(IntPtr address, int[] offsets, out Address end)
    {
        end = default;

        return !IsClosed && Follow(address, offsets).TryUnwrap(out end, out _);
    }
}
