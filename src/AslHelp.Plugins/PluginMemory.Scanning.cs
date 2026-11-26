using AslHelp.Memory;
using AslHelp.Memory.Scanning;
using System;
using System.Collections.Generic;
using MemoryScan = AslHelp.Memory.Scanning.Scan;

namespace AslHelp.Plugins;

public sealed partial class PluginMemory
{
    /// <summary>
    ///     Finds the 1st match of a signature in the main module.
    /// </summary>
    /// <remarks>
    ///     A signature is hex pairs with <c>??</c> for a byte that can be anything, like <c>48 8B 05 ?? ?? ?? ??</c>. Only the
    ///     readable memory gets searched.
    /// </remarks>
    /// <param name="signature">The signature.</param>
    /// <param name="offset">The number of bytes to add to the match.</param>
    /// <returns>
    ///     The address of the match plus <paramref name="offset"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The signature is invalid or doesn't match.
    /// </exception>
    public IntPtr Scan(string signature, int offset = 0)
    {
        var module = MainModule;

        return ScanFirst(module.Range, signature, offset)
            ?? throw new InvalidOperationException(SR.FormatScanNotFoundInModule(signature, module.Name));
    }

    /// <summary>
    ///     Finds the 1st match of a signature in a module.
    /// </summary>
    /// <param name="module">The file name of the module, like <c>game.dll</c>.</param>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes to add to the match.</param>
    /// <returns>
    ///     The address of the match plus <paramref name="offset"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The module isn't loaded or the signature is invalid or doesn't match.
    /// </exception>
    public IntPtr Scan(string module, string signature, int offset = 0)
    {
        var found = GetModule(module);

        return ScanFirst(found.Range, signature, offset)
            ?? throw new InvalidOperationException(SR.FormatScanNotFoundInModule(signature, found.Name));
    }

    /// <summary>
    ///     Finds the 1st match of a signature in the bytes at an address.
    /// </summary>
    /// <param name="start">The address of the 1st byte to search.</param>
    /// <param name="size">The number of bytes to search.</param>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes to add to the match.</param>
    /// <returns>
    ///     The address of the match plus <paramref name="offset"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="size"/> is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The signature is invalid or doesn't match.
    /// </exception>
    public IntPtr Scan(IntPtr start, int size, string signature, int offset = 0)
    {
        var range = ToRange(start, size);

        return ScanFirst(range, signature, offset)
            ?? throw new InvalidOperationException(SR.FormatScanNotFoundInRange(signature, range.Start, size));
    }

    /// <summary>
    ///     Finds every match of a signature in the main module.
    /// </summary>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes to add to each match.</param>
    /// <returns>
    ///     The addresses of the matches plus <paramref name="offset"/> in order. Empty when nothing matches.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The signature is invalid.
    /// </exception>
    public IntPtr[] ScanAll(string signature, int offset = 0)
    {
        return ScanAll(MainModule.Range, signature, offset);
    }

    /// <summary>
    ///     Finds every match of a signature in a module.
    /// </summary>
    /// <param name="module">The file name of the module, like <c>game.dll</c>.</param>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes to add to each match.</param>
    /// <returns>
    ///     The addresses of the matches plus <paramref name="offset"/> in order. Empty when nothing matches.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The module isn't loaded or the signature is invalid.
    /// </exception>
    public IntPtr[] ScanAll(string module, string signature, int offset = 0)
    {
        return ScanAll(GetModule(module).Range, signature, offset);
    }

    /// <summary>
    ///     Finds every match of a signature in the bytes at an address.
    /// </summary>
    /// <param name="start">The address of the 1st byte to search.</param>
    /// <param name="size">The number of bytes to search.</param>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes to add to each match.</param>
    /// <returns>
    ///     The addresses of the matches plus <paramref name="offset"/> in order. Empty when nothing matches.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="size"/> is negative.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The signature is invalid.
    /// </exception>
    public IntPtr[] ScanAll(IntPtr start, int size, string signature, int offset = 0)
    {
        return ScanAll(ToRange(start, size), signature, offset);
    }

    /// <summary>
    ///     Reads the global that an instruction points at, like the <c>05</c> form of <c>48 8B 05</c>.
    /// </summary>
    /// <remarks>
    ///     In a 64-bit game the operand is a 4-byte distance from the end of the instruction. In a 32-bit game it's the
    ///     address of the global.
    /// </remarks>
    /// <param name="address">The address of the operand, like a match of <see cref="Scan(string, int)"/> with an offset.</param>
    /// <param name="size">The number of bytes from the operand to the end of the instruction.</param>
    /// <returns>
    ///     The address of the global.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     The read failed.
    /// </exception>
    public IntPtr ReadGlobal(IntPtr address, int size = 4)
    {
        return ToIntPtr(Unwrap(AddressResolver.Relative(0, size)(Remote, ToAddress(address))));
    }

    /// <summary>
    ///     Reads the target of a near call or jump, like <c>E8</c> or <c>E9</c>.
    /// </summary>
    /// <remarks>
    ///     The operand is a 4-byte distance from the end of the instruction in a 32-bit and a 64-bit game.
    /// </remarks>
    /// <param name="address">The address of the operand, like a match of <see cref="Scan(string, int)"/> with an offset.</param>
    /// <param name="size">The number of bytes from the operand to the end of the instruction.</param>
    /// <returns>
    ///     The address of the target.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     The read failed.
    /// </exception>
    public IntPtr ReadBranch(IntPtr address, int size = 4)
    {
        return ToIntPtr(Unwrap(AddressResolver.Displacement(0, size)(Remote, ToAddress(address))));
    }

    private static MemoryRange ToRange(IntPtr start, int size)
    {
        if (size < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, null);
        }

        return new(ToAddress(start), (ulong)size);
    }

    // Cut the regions to the range, because Windows returns whole regions and the 1st one can start before the range.
    private static IEnumerable<MemoryRange> Clamp(IEnumerable<MemoryRange> ranges, MemoryRange bounds)
    {
        foreach (var range in ranges)
        {
            var start = range.Start > bounds.Start ? range.Start : bounds.Start;
            var end = range.End < bounds.End ? range.End : bounds.End;

            if (end > start)
            {
                yield return new(start, (ulong)(end - start));
            }
        }
    }

    // Check the chars first, because AslHelp.Memory reads any other char as a wildcard and 0x48 would scan for 0? 48.
    private static bool IsSignature(string signature)
    {
        foreach (char c in signature)
        {
            if (!Uri.IsHexDigit(c) && c != '?' && !char.IsWhiteSpace(c))
            {
                return false;
            }
        }

        return true;
    }

    private IntPtr? ScanFirst(MemoryRange range, string signature, int offset)
    {
        foreach (var match in Matches(range, signature))
        {
            return ToIntPtr(match + offset);
        }

        return null;
    }

    private IntPtr[] ScanAll(MemoryRange range, string signature, int offset)
    {
        List<IntPtr> matches = [];
        foreach (var match in Matches(range, signature))
        {
            matches.Add(ToIntPtr(match + offset));
        }

        return [.. matches];
    }

    private IEnumerable<Address> Matches(MemoryRange range, string signature)
    {
        ArgumentNullException.ThrowIfNull(signature);

        if (!IsSignature(signature) || !ScanPattern.TryParse(signature, out var pattern))
        {
            throw new InvalidOperationException(SR.FormatScanInvalidSignature(signature));
        }

        var regions = Unwrap(Remote.GetRegions(range));

        return MemoryScan.Ranges(Remote, Clamp(regions.MergeReadable(), range), pattern);
    }
}
