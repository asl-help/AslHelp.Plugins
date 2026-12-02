using AslHelp.Memory;
using AslHelp.Memory.Scanning;
using System;
using System.Collections.Generic;

namespace AslHelp.Plugins;

public sealed partial class PluginMemory
{
    /// <summary>
    ///     Finds the 1st match of a signature in the main module and returns the address of the match plus <paramref name="offset"/>.
    /// </summary>
    /// <remarks>
    ///     A signature is hex pairs with <c>??</c> for a byte that can be anything. Only the readable memory gets searched.
    /// </remarks>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes to add to the match.</param>
    /// <returns>
    ///     The address of the match plus <paramref name="offset"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The signature doesn't match, Windows didn't list the memory of the game process or the game process changed.
    /// </exception>
    public IntPtr Scan(string signature, int offset = 0)
    {
        var pattern = ScanPattern.Parse(signature);

        var module = MainModule;

        return First(module.Range, pattern, offset, null)
            ?? throw new InvalidOperationException(SR.FormatScanNotFoundInModule(signature, module.Name));
    }

    /// <summary>
    ///     Finds the 1st match of a signature in a module and returns the address of the match plus <paramref name="offset"/>.
    /// </summary>
    /// <param name="module">The file name of the module, like <c>game.dll</c>, which matches ignoring case.</param>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes to add to the match.</param>
    /// <returns>
    ///     The address of the match plus <paramref name="offset"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The module isn't loaded, the signature doesn't match, Windows didn't list the memory of the game process or the game process
    ///     changed.
    /// </exception>
    public IntPtr Scan(string module, string signature, int offset = 0)
    {
        ArgumentNullException.ThrowIfNull(module);
        var pattern = ScanPattern.Parse(signature);

        var found = Modules[module];

        return First(found.Range, pattern, offset, null)
            ?? throw new InvalidOperationException(SR.FormatScanNotFoundInModule(signature, found.Name));
    }

    /// <summary>
    ///     Finds the 1st match of a signature in a module and returns the address of the match plus <paramref name="offset"/>.
    /// </summary>
    /// <param name="module">The module, like <see cref="MainModule"/>.</param>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes to add to the match.</param>
    /// <returns>
    ///     The address of the match plus <paramref name="offset"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The signature doesn't match, Windows didn't list the memory of the game process or the game process changed.
    /// </exception>
    public IntPtr Scan(PluginModule module, string signature, int offset = 0)
    {
        ArgumentNullException.ThrowIfNull(module);
        var pattern = ScanPattern.Parse(signature);

        return First(module.Range, pattern, offset, null)
            ?? throw new InvalidOperationException(SR.FormatScanNotFoundInModule(signature, module.Name));
    }

    /// <summary>
    ///     Finds the 1st match of a signature in the bytes at an address and returns the address of the match plus <paramref
    ///     name="offset"/>.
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
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The signature doesn't match, Windows didn't list the memory of the game process or the game process changed.
    /// </exception>
    public IntPtr Scan(IntPtr start, int size, string signature, int offset = 0)
    {
        var range = ToRange(start, size);
        var pattern = ScanPattern.Parse(signature);

        return First(range, pattern, offset, null)
            ?? throw new InvalidOperationException(SR.FormatScanNotFoundInRange(signature, range.Start, size));
    }

    /// <summary>
    ///     Finds the 1st match of a signature in the main module and returns the global that the instruction at the match plus <paramref
    ///     name="offset"/> points at.
    /// </summary>
    /// <remarks>
    ///     On x64 the operand is relative to the end of the instruction. On x86 it is the address itself.
    /// </remarks>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes from the match to the 4-byte operand of the instruction.</param>
    /// <param name="tail">The number of bytes from the start of the operand to the end of the instruction, 4 or more.</param>
    /// <returns>
    ///     The global that the instruction at the match plus <paramref name="offset"/> points at.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="tail"/> is less than 4.
    /// </exception>
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The signature doesn't match, the read at the match fails, Windows didn't list the memory of the game process or the game process
    ///     changed.
    /// </exception>
    public IntPtr ScanGlobal(string signature, int offset = 0, int tail = 4)
    {
        ThrowIfBelowOperand(tail);
        var pattern = ScanPattern.Parse(signature);

        var module = MainModule;

        return First(module.Range, pattern, offset, OperandRead.Global(tail))
            ?? throw new InvalidOperationException(SR.FormatScanNotFoundInModule(signature, module.Name));
    }

    /// <summary>
    ///     Finds the 1st match of a signature in a module and returns the global that the instruction at the match plus <paramref
    ///     name="offset"/> points at.
    /// </summary>
    /// <remarks>
    ///     On x64 the operand is relative to the end of the instruction. On x86 it is the address itself.
    /// </remarks>
    /// <param name="module">The file name of the module, like <c>game.dll</c>, which matches ignoring case.</param>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes from the match to the 4-byte operand of the instruction.</param>
    /// <param name="tail">The number of bytes from the start of the operand to the end of the instruction, 4 or more.</param>
    /// <returns>
    ///     The global that the instruction at the match plus <paramref name="offset"/> points at.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="tail"/> is less than 4.
    /// </exception>
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The module isn't loaded, the signature doesn't match, the read at the match fails, Windows didn't list the memory of the game
    ///     process or the game process changed.
    /// </exception>
    public IntPtr ScanGlobal(string module, string signature, int offset = 0, int tail = 4)
    {
        ArgumentNullException.ThrowIfNull(module);
        ThrowIfBelowOperand(tail);
        var pattern = ScanPattern.Parse(signature);

        var found = Modules[module];

        return First(found.Range, pattern, offset, OperandRead.Global(tail))
            ?? throw new InvalidOperationException(SR.FormatScanNotFoundInModule(signature, found.Name));
    }

    /// <summary>
    ///     Finds the 1st match of a signature in a module and returns the global that the instruction at the match plus <paramref
    ///     name="offset"/> points at.
    /// </summary>
    /// <remarks>
    ///     On x64 the operand is relative to the end of the instruction. On x86 it is the address itself.
    /// </remarks>
    /// <param name="module">The module, like <see cref="MainModule"/>.</param>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes from the match to the 4-byte operand of the instruction.</param>
    /// <param name="tail">The number of bytes from the start of the operand to the end of the instruction, 4 or more.</param>
    /// <returns>
    ///     The global that the instruction at the match plus <paramref name="offset"/> points at.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="tail"/> is less than 4.
    /// </exception>
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The signature doesn't match, the read at the match fails, Windows didn't list the memory of the game process or the game process
    ///     changed.
    /// </exception>
    public IntPtr ScanGlobal(PluginModule module, string signature, int offset = 0, int tail = 4)
    {
        ArgumentNullException.ThrowIfNull(module);
        ThrowIfBelowOperand(tail);
        var pattern = ScanPattern.Parse(signature);

        return First(module.Range, pattern, offset, OperandRead.Global(tail))
            ?? throw new InvalidOperationException(SR.FormatScanNotFoundInModule(signature, module.Name));
    }

    /// <summary>
    ///     Finds the 1st match of a signature in the bytes at an address and returns the global that the instruction at the match plus
    ///     <paramref name="offset"/> points at.
    /// </summary>
    /// <remarks>
    ///     On x64 the operand is relative to the end of the instruction. On x86 it is the address itself.
    /// </remarks>
    /// <param name="start">The address of the 1st byte to search.</param>
    /// <param name="size">The number of bytes to search.</param>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes from the match to the 4-byte operand of the instruction.</param>
    /// <param name="tail">The number of bytes from the start of the operand to the end of the instruction, 4 or more.</param>
    /// <returns>
    ///     The global that the instruction at the match plus <paramref name="offset"/> points at.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="size"/> is negative or <paramref name="tail"/> is less than 4.
    /// </exception>
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The signature doesn't match, the read at the match fails, Windows didn't list the memory of the game process or the game process
    ///     changed.
    /// </exception>
    public IntPtr ScanGlobal(IntPtr start, int size, string signature, int offset = 0, int tail = 4)
    {
        ThrowIfBelowOperand(tail);
        var range = ToRange(start, size);
        var pattern = ScanPattern.Parse(signature);

        return First(range, pattern, offset, OperandRead.Global(tail))
            ?? throw new InvalidOperationException(SR.FormatScanNotFoundInRange(signature, range.Start, size));
    }

    /// <summary>
    ///     Finds the 1st match of a signature in the main module and returns the target of the call or jump at the match plus <paramref
    ///     name="offset"/>.
    /// </summary>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes from the match to the 4-byte operand of the call or jump.</param>
    /// <param name="tail">The number of bytes from the start of the operand to the end of the instruction, 4 or more.</param>
    /// <returns>
    ///     The target of the call or jump at the match plus <paramref name="offset"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="tail"/> is less than 4.
    /// </exception>
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The signature doesn't match, the read at the match fails, Windows didn't list the memory of the game process or the game process
    ///     changed.
    /// </exception>
    public IntPtr ScanBranch(string signature, int offset = 0, int tail = 4)
    {
        ThrowIfBelowOperand(tail);
        var pattern = ScanPattern.Parse(signature);

        var module = MainModule;

        return First(module.Range, pattern, offset, OperandRead.Branch(tail))
            ?? throw new InvalidOperationException(SR.FormatScanNotFoundInModule(signature, module.Name));
    }

    /// <summary>
    ///     Finds the 1st match of a signature in a module and returns the target of the call or jump at the match plus <paramref
    ///     name="offset"/>.
    /// </summary>
    /// <param name="module">The file name of the module, like <c>game.dll</c>, which matches ignoring case.</param>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes from the match to the 4-byte operand of the call or jump.</param>
    /// <param name="tail">The number of bytes from the start of the operand to the end of the instruction, 4 or more.</param>
    /// <returns>
    ///     The target of the call or jump at the match plus <paramref name="offset"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="tail"/> is less than 4.
    /// </exception>
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The module isn't loaded, the signature doesn't match, the read at the match fails, Windows didn't list the memory of the game
    ///     process or the game process changed.
    /// </exception>
    public IntPtr ScanBranch(string module, string signature, int offset = 0, int tail = 4)
    {
        ArgumentNullException.ThrowIfNull(module);
        ThrowIfBelowOperand(tail);
        var pattern = ScanPattern.Parse(signature);

        var found = Modules[module];

        return First(found.Range, pattern, offset, OperandRead.Branch(tail))
            ?? throw new InvalidOperationException(SR.FormatScanNotFoundInModule(signature, found.Name));
    }

    /// <summary>
    ///     Finds the 1st match of a signature in a module and returns the target of the call or jump at the match plus <paramref
    ///     name="offset"/>.
    /// </summary>
    /// <param name="module">The module, like <see cref="MainModule"/>.</param>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes from the match to the 4-byte operand of the call or jump.</param>
    /// <param name="tail">The number of bytes from the start of the operand to the end of the instruction, 4 or more.</param>
    /// <returns>
    ///     The target of the call or jump at the match plus <paramref name="offset"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="tail"/> is less than 4.
    /// </exception>
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The signature doesn't match, the read at the match fails, Windows didn't list the memory of the game process or the game process
    ///     changed.
    /// </exception>
    public IntPtr ScanBranch(PluginModule module, string signature, int offset = 0, int tail = 4)
    {
        ArgumentNullException.ThrowIfNull(module);
        ThrowIfBelowOperand(tail);
        var pattern = ScanPattern.Parse(signature);

        return First(module.Range, pattern, offset, OperandRead.Branch(tail))
            ?? throw new InvalidOperationException(SR.FormatScanNotFoundInModule(signature, module.Name));
    }

    /// <summary>
    ///     Finds the 1st match of a signature in the bytes at an address and returns the target of the call or jump at the match plus
    ///     <paramref name="offset"/>.
    /// </summary>
    /// <param name="start">The address of the 1st byte to search.</param>
    /// <param name="size">The number of bytes to search.</param>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes from the match to the 4-byte operand of the call or jump.</param>
    /// <param name="tail">The number of bytes from the start of the operand to the end of the instruction, 4 or more.</param>
    /// <returns>
    ///     The target of the call or jump at the match plus <paramref name="offset"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="size"/> is negative or <paramref name="tail"/> is less than 4.
    /// </exception>
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The signature doesn't match, the read at the match fails, Windows didn't list the memory of the game process or the game process
    ///     changed.
    /// </exception>
    public IntPtr ScanBranch(IntPtr start, int size, string signature, int offset = 0, int tail = 4)
    {
        ThrowIfBelowOperand(tail);
        var range = ToRange(start, size);
        var pattern = ScanPattern.Parse(signature);

        return First(range, pattern, offset, OperandRead.Branch(tail))
            ?? throw new InvalidOperationException(SR.FormatScanNotFoundInRange(signature, range.Start, size));
    }

    /// <summary>
    ///     Finds every match of a signature in the main module and returns the address of the match plus <paramref name="offset"/> for
    ///     each.
    /// </summary>
    /// <remarks>
    ///     Lists the readable memory once and reads it in parts while the script enumerates the matches, so a <see langword="foreach"/>
    ///     that stops early stops the reads.
    /// </remarks>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes to add to the match.</param>
    /// <returns>
    ///     The addresses in the order of the memory. Empty when nothing matches.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     Windows didn't list the memory of the game process or the game process changed.
    /// </exception>
    public IEnumerable<IntPtr> ScanAll(string signature, int offset = 0)
    {
        var pattern = ScanPattern.Parse(signature);

        return All(MainModule.Range, pattern, offset, null);
    }

    /// <summary>
    ///     Finds every match of a signature in a module and returns the address of the match plus <paramref name="offset"/> for each.
    /// </summary>
    /// <remarks>
    ///     Lists the readable memory once and reads it in parts while the script enumerates the matches, so a <see langword="foreach"/>
    ///     that stops early stops the reads.
    /// </remarks>
    /// <param name="module">The file name of the module, like <c>game.dll</c>, which matches ignoring case.</param>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes to add to the match.</param>
    /// <returns>
    ///     The addresses in the order of the memory. Empty when nothing matches.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The module isn't loaded, Windows didn't list the memory of the game process or the game process changed.
    /// </exception>
    public IEnumerable<IntPtr> ScanAll(string module, string signature, int offset = 0)
    {
        ArgumentNullException.ThrowIfNull(module);
        var pattern = ScanPattern.Parse(signature);

        return All(Modules[module].Range, pattern, offset, null);
    }

    /// <summary>
    ///     Finds every match of a signature in a module and returns the address of the match plus <paramref name="offset"/> for each.
    /// </summary>
    /// <remarks>
    ///     Lists the readable memory once and reads it in parts while the script enumerates the matches, so a <see langword="foreach"/>
    ///     that stops early stops the reads.
    /// </remarks>
    /// <param name="module">The module, like <see cref="MainModule"/>.</param>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes to add to the match.</param>
    /// <returns>
    ///     The addresses in the order of the memory. Empty when nothing matches.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     Windows didn't list the memory of the game process or the game process changed.
    /// </exception>
    public IEnumerable<IntPtr> ScanAll(PluginModule module, string signature, int offset = 0)
    {
        ArgumentNullException.ThrowIfNull(module);
        var pattern = ScanPattern.Parse(signature);

        return All(module.Range, pattern, offset, null);
    }

    /// <summary>
    ///     Finds every match of a signature in the bytes at an address and returns the address of the match plus <paramref name="offset"/>
    ///     for each.
    /// </summary>
    /// <remarks>
    ///     Lists the readable memory once and reads it in parts while the script enumerates the matches, so a <see langword="foreach"/>
    ///     that stops early stops the reads.
    /// </remarks>
    /// <param name="start">The address of the 1st byte to search.</param>
    /// <param name="size">The number of bytes to search.</param>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes to add to the match.</param>
    /// <returns>
    ///     The addresses in the order of the memory. Empty when nothing matches.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="size"/> is negative.
    /// </exception>
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     Windows didn't list the memory of the game process or the game process changed.
    /// </exception>
    public IEnumerable<IntPtr> ScanAll(IntPtr start, int size, string signature, int offset = 0)
    {
        var range = ToRange(start, size);
        var pattern = ScanPattern.Parse(signature);

        return All(range, pattern, offset, null);
    }

    /// <summary>
    ///     Finds every match of a signature in the main module and returns the global that the instruction at the match plus <paramref
    ///     name="offset"/> points at for each.
    /// </summary>
    /// <remarks>
    ///     On x64 the operand is relative to the end of the instruction. On x86 it is the address itself. Lists the readable memory once
    ///     and reads it in parts while the script enumerates the matches, so a <see langword="foreach"/> that stops early stops the reads.
    ///     Leaves out a match whose read fails.
    /// </remarks>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes from the match to the 4-byte operand of the instruction.</param>
    /// <param name="tail">The number of bytes from the start of the operand to the end of the instruction, 4 or more.</param>
    /// <returns>
    ///     The addresses in the order of the memory. Empty when nothing matches.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="tail"/> is less than 4.
    /// </exception>
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     Windows didn't list the memory of the game process or the game process changed.
    /// </exception>
    public IEnumerable<IntPtr> ScanAllGlobal(string signature, int offset = 0, int tail = 4)
    {
        ThrowIfBelowOperand(tail);
        var pattern = ScanPattern.Parse(signature);

        return All(MainModule.Range, pattern, offset, OperandRead.Global(tail));
    }

    /// <summary>
    ///     Finds every match of a signature in a module and returns the global that the instruction at the match plus <paramref
    ///     name="offset"/> points at for each.
    /// </summary>
    /// <remarks>
    ///     On x64 the operand is relative to the end of the instruction. On x86 it is the address itself. Lists the readable memory once
    ///     and reads it in parts while the script enumerates the matches, so a <see langword="foreach"/> that stops early stops the reads.
    ///     Leaves out a match whose read fails.
    /// </remarks>
    /// <param name="module">The file name of the module, like <c>game.dll</c>, which matches ignoring case.</param>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes from the match to the 4-byte operand of the instruction.</param>
    /// <param name="tail">The number of bytes from the start of the operand to the end of the instruction, 4 or more.</param>
    /// <returns>
    ///     The addresses in the order of the memory. Empty when nothing matches.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="tail"/> is less than 4.
    /// </exception>
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The module isn't loaded, Windows didn't list the memory of the game process or the game process changed.
    /// </exception>
    public IEnumerable<IntPtr> ScanAllGlobal(string module, string signature, int offset = 0, int tail = 4)
    {
        ArgumentNullException.ThrowIfNull(module);
        ThrowIfBelowOperand(tail);
        var pattern = ScanPattern.Parse(signature);

        return All(Modules[module].Range, pattern, offset, OperandRead.Global(tail));
    }

    /// <summary>
    ///     Finds every match of a signature in a module and returns the global that the instruction at the match plus <paramref
    ///     name="offset"/> points at for each.
    /// </summary>
    /// <remarks>
    ///     On x64 the operand is relative to the end of the instruction. On x86 it is the address itself. Lists the readable memory once
    ///     and reads it in parts while the script enumerates the matches, so a <see langword="foreach"/> that stops early stops the reads.
    ///     Leaves out a match whose read fails.
    /// </remarks>
    /// <param name="module">The module, like <see cref="MainModule"/>.</param>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes from the match to the 4-byte operand of the instruction.</param>
    /// <param name="tail">The number of bytes from the start of the operand to the end of the instruction, 4 or more.</param>
    /// <returns>
    ///     The addresses in the order of the memory. Empty when nothing matches.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="tail"/> is less than 4.
    /// </exception>
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     Windows didn't list the memory of the game process or the game process changed.
    /// </exception>
    public IEnumerable<IntPtr> ScanAllGlobal(PluginModule module, string signature, int offset = 0, int tail = 4)
    {
        ArgumentNullException.ThrowIfNull(module);
        ThrowIfBelowOperand(tail);
        var pattern = ScanPattern.Parse(signature);

        return All(module.Range, pattern, offset, OperandRead.Global(tail));
    }

    /// <summary>
    ///     Finds every match of a signature in the bytes at an address and returns the global that the instruction at the match plus
    ///     <paramref name="offset"/> points at for each.
    /// </summary>
    /// <remarks>
    ///     On x64 the operand is relative to the end of the instruction. On x86 it is the address itself. Lists the readable memory once
    ///     and reads it in parts while the script enumerates the matches, so a <see langword="foreach"/> that stops early stops the reads.
    ///     Leaves out a match whose read fails.
    /// </remarks>
    /// <param name="start">The address of the 1st byte to search.</param>
    /// <param name="size">The number of bytes to search.</param>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes from the match to the 4-byte operand of the instruction.</param>
    /// <param name="tail">The number of bytes from the start of the operand to the end of the instruction, 4 or more.</param>
    /// <returns>
    ///     The addresses in the order of the memory. Empty when nothing matches.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="size"/> is negative or <paramref name="tail"/> is less than 4.
    /// </exception>
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     Windows didn't list the memory of the game process or the game process changed.
    /// </exception>
    public IEnumerable<IntPtr> ScanAllGlobal(IntPtr start, int size, string signature, int offset = 0, int tail = 4)
    {
        ThrowIfBelowOperand(tail);
        var range = ToRange(start, size);
        var pattern = ScanPattern.Parse(signature);

        return All(range, pattern, offset, OperandRead.Global(tail));
    }

    /// <summary>
    ///     Finds every match of a signature in the main module and returns the target of the call or jump at the match plus <paramref
    ///     name="offset"/> for each.
    /// </summary>
    /// <remarks>
    ///     Lists the readable memory once and reads it in parts while the script enumerates the matches, so a <see langword="foreach"/>
    ///     that stops early stops the reads. Leaves out a match whose read fails.
    /// </remarks>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes from the match to the 4-byte operand of the call or jump.</param>
    /// <param name="tail">The number of bytes from the start of the operand to the end of the instruction, 4 or more.</param>
    /// <returns>
    ///     The addresses in the order of the memory. Empty when nothing matches.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="tail"/> is less than 4.
    /// </exception>
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     Windows didn't list the memory of the game process or the game process changed.
    /// </exception>
    public IEnumerable<IntPtr> ScanAllBranch(string signature, int offset = 0, int tail = 4)
    {
        ThrowIfBelowOperand(tail);
        var pattern = ScanPattern.Parse(signature);

        return All(MainModule.Range, pattern, offset, OperandRead.Branch(tail));
    }

    /// <summary>
    ///     Finds every match of a signature in a module and returns the target of the call or jump at the match plus <paramref
    ///     name="offset"/> for each.
    /// </summary>
    /// <remarks>
    ///     Lists the readable memory once and reads it in parts while the script enumerates the matches, so a <see langword="foreach"/>
    ///     that stops early stops the reads. Leaves out a match whose read fails.
    /// </remarks>
    /// <param name="module">The file name of the module, like <c>game.dll</c>, which matches ignoring case.</param>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes from the match to the 4-byte operand of the call or jump.</param>
    /// <param name="tail">The number of bytes from the start of the operand to the end of the instruction, 4 or more.</param>
    /// <returns>
    ///     The addresses in the order of the memory. Empty when nothing matches.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="tail"/> is less than 4.
    /// </exception>
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The module isn't loaded, Windows didn't list the memory of the game process or the game process changed.
    /// </exception>
    public IEnumerable<IntPtr> ScanAllBranch(string module, string signature, int offset = 0, int tail = 4)
    {
        ArgumentNullException.ThrowIfNull(module);
        ThrowIfBelowOperand(tail);
        var pattern = ScanPattern.Parse(signature);

        return All(Modules[module].Range, pattern, offset, OperandRead.Branch(tail));
    }

    /// <summary>
    ///     Finds every match of a signature in a module and returns the target of the call or jump at the match plus <paramref
    ///     name="offset"/> for each.
    /// </summary>
    /// <remarks>
    ///     Lists the readable memory once and reads it in parts while the script enumerates the matches, so a <see langword="foreach"/>
    ///     that stops early stops the reads. Leaves out a match whose read fails.
    /// </remarks>
    /// <param name="module">The module, like <see cref="MainModule"/>.</param>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes from the match to the 4-byte operand of the call or jump.</param>
    /// <param name="tail">The number of bytes from the start of the operand to the end of the instruction, 4 or more.</param>
    /// <returns>
    ///     The addresses in the order of the memory. Empty when nothing matches.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="tail"/> is less than 4.
    /// </exception>
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     Windows didn't list the memory of the game process or the game process changed.
    /// </exception>
    public IEnumerable<IntPtr> ScanAllBranch(PluginModule module, string signature, int offset = 0, int tail = 4)
    {
        ArgumentNullException.ThrowIfNull(module);
        ThrowIfBelowOperand(tail);
        var pattern = ScanPattern.Parse(signature);

        return All(module.Range, pattern, offset, OperandRead.Branch(tail));
    }

    /// <summary>
    ///     Finds every match of a signature in the bytes at an address and returns the target of the call or jump at the match plus
    ///     <paramref name="offset"/> for each.
    /// </summary>
    /// <remarks>
    ///     Lists the readable memory once and reads it in parts while the script enumerates the matches, so a <see langword="foreach"/>
    ///     that stops early stops the reads. Leaves out a match whose read fails.
    /// </remarks>
    /// <param name="start">The address of the 1st byte to search.</param>
    /// <param name="size">The number of bytes to search.</param>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes from the match to the 4-byte operand of the call or jump.</param>
    /// <param name="tail">The number of bytes from the start of the operand to the end of the instruction, 4 or more.</param>
    /// <returns>
    ///     The addresses in the order of the memory. Empty when nothing matches.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="size"/> is negative or <paramref name="tail"/> is less than 4.
    /// </exception>
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     Windows didn't list the memory of the game process or the game process changed.
    /// </exception>
    public IEnumerable<IntPtr> ScanAllBranch(IntPtr start, int size, string signature, int offset = 0, int tail = 4)
    {
        ThrowIfBelowOperand(tail);
        var range = ToRange(start, size);
        var pattern = ScanPattern.Parse(signature);

        return All(range, pattern, offset, OperandRead.Branch(tail));
    }

    /// <summary>
    ///     Finds the 1st match of a signature in the main module like <see cref="Scan(string, int)"/>, but returns <see langword="false"/>
    ///     instead of throwing when the game, the module, a read or the match fails.
    /// </summary>
    /// <remarks>
    ///     A wrong argument still throws, like a signature with half a hex pair.
    /// </remarks>
    /// <param name="address">The address of the match plus the offset. <see cref="IntPtr.Zero"/> when the scan failed.</param>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes to add to the match.</param>
    /// <returns>
    ///     <see langword="true"/> when the scan worked.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    public bool TryScan(out IntPtr address, string signature, int offset = 0)
    {
        var pattern = ScanPattern.Parse(signature);

        address = IntPtr.Zero;

        return TryFindModule(null, out var module) && TryFirst(module.Range, pattern, offset, null, out address);
    }

    /// <summary>
    ///     Finds the 1st match of a signature in a module like <see cref="Scan(string, string, int)"/>, but returns <see langword="false"/>
    ///     instead of throwing when the game, the module, a read or the match fails.
    /// </summary>
    /// <remarks>
    ///     A wrong argument still throws, like a signature with half a hex pair.
    /// </remarks>
    /// <param name="address">The address of the match plus the offset. <see cref="IntPtr.Zero"/> when the scan failed.</param>
    /// <param name="module">The file name of the module, like <c>game.dll</c>, which matches ignoring case.</param>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes to add to the match.</param>
    /// <returns>
    ///     <see langword="true"/> when the scan worked.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    public bool TryScan(out IntPtr address, string module, string signature, int offset = 0)
    {
        ArgumentNullException.ThrowIfNull(module);
        var pattern = ScanPattern.Parse(signature);

        address = IntPtr.Zero;

        return TryFindModule(module, out var found) && TryFirst(found.Range, pattern, offset, null, out address);
    }

    /// <summary>
    ///     Finds the 1st match of a signature in a module like <see cref="Scan(PluginModule, string, int)"/>, but returns <see
    ///     langword="false"/> instead of throwing when the game, the module, a read or the match fails.
    /// </summary>
    /// <remarks>
    ///     A wrong argument still throws, like a signature with half a hex pair.
    /// </remarks>
    /// <param name="address">The address of the match plus the offset. <see cref="IntPtr.Zero"/> when the scan failed.</param>
    /// <param name="module">The module, like <see cref="MainModule"/>.</param>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes to add to the match.</param>
    /// <returns>
    ///     <see langword="true"/> when the scan worked.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    public bool TryScan(out IntPtr address, PluginModule module, string signature, int offset = 0)
    {
        ArgumentNullException.ThrowIfNull(module);
        var pattern = ScanPattern.Parse(signature);

        address = IntPtr.Zero;

        return TryFirst(module.Range, pattern, offset, null, out address);
    }

    /// <summary>
    ///     Finds the 1st match of a signature in the bytes at an address like <see cref="Scan(IntPtr, int, string, int)"/>, but returns
    ///     <see langword="false"/> instead of throwing when the game, the module, a read or the match fails.
    /// </summary>
    /// <remarks>
    ///     A wrong argument still throws, like a signature with half a hex pair.
    /// </remarks>
    /// <param name="address">The address of the match plus the offset. <see cref="IntPtr.Zero"/> when the scan failed.</param>
    /// <param name="start">The address of the 1st byte to search.</param>
    /// <param name="size">The number of bytes to search.</param>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes to add to the match.</param>
    /// <returns>
    ///     <see langword="true"/> when the scan worked.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="size"/> is negative.
    /// </exception>
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    public bool TryScan(out IntPtr address, IntPtr start, int size, string signature, int offset = 0)
    {
        var range = ToRange(start, size);
        var pattern = ScanPattern.Parse(signature);

        address = IntPtr.Zero;

        return TryFirst(range, pattern, offset, null, out address);
    }

    /// <summary>
    ///     Finds the 1st match of a signature in the main module like <see cref="ScanGlobal(string, int, int)"/>, but returns <see
    ///     langword="false"/> instead of throwing when the game, the module, a read or the match fails.
    /// </summary>
    /// <remarks>
    ///     On x64 the operand is relative to the end of the instruction. On x86 it is the address itself. A wrong argument still throws,
    ///     like a signature with half a hex pair.
    /// </remarks>
    /// <param name="address">The global that the instruction at the match plus the offset points at. <see cref="IntPtr.Zero"/> when the scan failed.</param>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes from the match to the 4-byte operand of the instruction.</param>
    /// <param name="tail">The number of bytes from the start of the operand to the end of the instruction, 4 or more.</param>
    /// <returns>
    ///     <see langword="true"/> when the scan worked.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="tail"/> is less than 4.
    /// </exception>
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    public bool TryScanGlobal(out IntPtr address, string signature, int offset = 0, int tail = 4)
    {
        ThrowIfBelowOperand(tail);
        var pattern = ScanPattern.Parse(signature);

        address = IntPtr.Zero;

        return TryFindModule(null, out var module) && TryFirst(module.Range, pattern, offset, OperandRead.Global(tail), out address);
    }

    /// <summary>
    ///     Finds the 1st match of a signature in a module like <see cref="ScanGlobal(string, string, int, int)"/>, but returns <see
    ///     langword="false"/> instead of throwing when the game, the module, a read or the match fails.
    /// </summary>
    /// <remarks>
    ///     On x64 the operand is relative to the end of the instruction. On x86 it is the address itself. A wrong argument still throws,
    ///     like a signature with half a hex pair.
    /// </remarks>
    /// <param name="address">The global that the instruction at the match plus the offset points at. <see cref="IntPtr.Zero"/> when the scan failed.</param>
    /// <param name="module">The file name of the module, like <c>game.dll</c>, which matches ignoring case.</param>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes from the match to the 4-byte operand of the instruction.</param>
    /// <param name="tail">The number of bytes from the start of the operand to the end of the instruction, 4 or more.</param>
    /// <returns>
    ///     <see langword="true"/> when the scan worked.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="tail"/> is less than 4.
    /// </exception>
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    public bool TryScanGlobal(out IntPtr address, string module, string signature, int offset = 0, int tail = 4)
    {
        ArgumentNullException.ThrowIfNull(module);
        ThrowIfBelowOperand(tail);
        var pattern = ScanPattern.Parse(signature);

        address = IntPtr.Zero;

        return TryFindModule(module, out var found) && TryFirst(found.Range, pattern, offset, OperandRead.Global(tail), out address);
    }

    /// <summary>
    ///     Finds the 1st match of a signature in a module like <see cref="ScanGlobal(PluginModule, string, int, int)"/>, but returns <see
    ///     langword="false"/> instead of throwing when the game, the module, a read or the match fails.
    /// </summary>
    /// <remarks>
    ///     On x64 the operand is relative to the end of the instruction. On x86 it is the address itself. A wrong argument still throws,
    ///     like a signature with half a hex pair.
    /// </remarks>
    /// <param name="address">The global that the instruction at the match plus the offset points at. <see cref="IntPtr.Zero"/> when the scan failed.</param>
    /// <param name="module">The module, like <see cref="MainModule"/>.</param>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes from the match to the 4-byte operand of the instruction.</param>
    /// <param name="tail">The number of bytes from the start of the operand to the end of the instruction, 4 or more.</param>
    /// <returns>
    ///     <see langword="true"/> when the scan worked.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="tail"/> is less than 4.
    /// </exception>
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    public bool TryScanGlobal(out IntPtr address, PluginModule module, string signature, int offset = 0, int tail = 4)
    {
        ArgumentNullException.ThrowIfNull(module);
        ThrowIfBelowOperand(tail);
        var pattern = ScanPattern.Parse(signature);

        address = IntPtr.Zero;

        return TryFirst(module.Range, pattern, offset, OperandRead.Global(tail), out address);
    }

    /// <summary>
    ///     Finds the 1st match of a signature in the bytes at an address like <see cref="ScanGlobal(IntPtr, int, string, int, int)"/>, but
    ///     returns <see langword="false"/> instead of throwing when the game, the module, a read or the match fails.
    /// </summary>
    /// <remarks>
    ///     On x64 the operand is relative to the end of the instruction. On x86 it is the address itself. A wrong argument still throws,
    ///     like a signature with half a hex pair.
    /// </remarks>
    /// <param name="address">The global that the instruction at the match plus the offset points at. <see cref="IntPtr.Zero"/> when the scan failed.</param>
    /// <param name="start">The address of the 1st byte to search.</param>
    /// <param name="size">The number of bytes to search.</param>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes from the match to the 4-byte operand of the instruction.</param>
    /// <param name="tail">The number of bytes from the start of the operand to the end of the instruction, 4 or more.</param>
    /// <returns>
    ///     <see langword="true"/> when the scan worked.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="size"/> is negative or <paramref name="tail"/> is less than 4.
    /// </exception>
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    public bool TryScanGlobal(out IntPtr address, IntPtr start, int size, string signature, int offset = 0, int tail = 4)
    {
        ThrowIfBelowOperand(tail);
        var range = ToRange(start, size);
        var pattern = ScanPattern.Parse(signature);

        address = IntPtr.Zero;

        return TryFirst(range, pattern, offset, OperandRead.Global(tail), out address);
    }

    /// <summary>
    ///     Finds the 1st match of a signature in the main module like <see cref="ScanBranch(string, int, int)"/>, but returns <see
    ///     langword="false"/> instead of throwing when the game, the module, a read or the match fails.
    /// </summary>
    /// <remarks>
    ///     A wrong argument still throws, like a signature with half a hex pair.
    /// </remarks>
    /// <param name="address">The target of the call or jump at the match plus the offset. <see cref="IntPtr.Zero"/> when the scan failed.</param>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes from the match to the 4-byte operand of the call or jump.</param>
    /// <param name="tail">The number of bytes from the start of the operand to the end of the instruction, 4 or more.</param>
    /// <returns>
    ///     <see langword="true"/> when the scan worked.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="tail"/> is less than 4.
    /// </exception>
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    public bool TryScanBranch(out IntPtr address, string signature, int offset = 0, int tail = 4)
    {
        ThrowIfBelowOperand(tail);
        var pattern = ScanPattern.Parse(signature);

        address = IntPtr.Zero;

        return TryFindModule(null, out var module) && TryFirst(module.Range, pattern, offset, OperandRead.Branch(tail), out address);
    }

    /// <summary>
    ///     Finds the 1st match of a signature in a module like <see cref="ScanBranch(string, string, int, int)"/>, but returns <see
    ///     langword="false"/> instead of throwing when the game, the module, a read or the match fails.
    /// </summary>
    /// <remarks>
    ///     A wrong argument still throws, like a signature with half a hex pair.
    /// </remarks>
    /// <param name="address">The target of the call or jump at the match plus the offset. <see cref="IntPtr.Zero"/> when the scan failed.</param>
    /// <param name="module">The file name of the module, like <c>game.dll</c>, which matches ignoring case.</param>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes from the match to the 4-byte operand of the call or jump.</param>
    /// <param name="tail">The number of bytes from the start of the operand to the end of the instruction, 4 or more.</param>
    /// <returns>
    ///     <see langword="true"/> when the scan worked.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="tail"/> is less than 4.
    /// </exception>
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    public bool TryScanBranch(out IntPtr address, string module, string signature, int offset = 0, int tail = 4)
    {
        ArgumentNullException.ThrowIfNull(module);
        ThrowIfBelowOperand(tail);
        var pattern = ScanPattern.Parse(signature);

        address = IntPtr.Zero;

        return TryFindModule(module, out var found) && TryFirst(found.Range, pattern, offset, OperandRead.Branch(tail), out address);
    }

    /// <summary>
    ///     Finds the 1st match of a signature in a module like <see cref="ScanBranch(PluginModule, string, int, int)"/>, but returns <see
    ///     langword="false"/> instead of throwing when the game, the module, a read or the match fails.
    /// </summary>
    /// <remarks>
    ///     A wrong argument still throws, like a signature with half a hex pair.
    /// </remarks>
    /// <param name="address">The target of the call or jump at the match plus the offset. <see cref="IntPtr.Zero"/> when the scan failed.</param>
    /// <param name="module">The module, like <see cref="MainModule"/>.</param>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes from the match to the 4-byte operand of the call or jump.</param>
    /// <param name="tail">The number of bytes from the start of the operand to the end of the instruction, 4 or more.</param>
    /// <returns>
    ///     <see langword="true"/> when the scan worked.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> or <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="tail"/> is less than 4.
    /// </exception>
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    public bool TryScanBranch(out IntPtr address, PluginModule module, string signature, int offset = 0, int tail = 4)
    {
        ArgumentNullException.ThrowIfNull(module);
        ThrowIfBelowOperand(tail);
        var pattern = ScanPattern.Parse(signature);

        address = IntPtr.Zero;

        return TryFirst(module.Range, pattern, offset, OperandRead.Branch(tail), out address);
    }

    /// <summary>
    ///     Finds the 1st match of a signature in the bytes at an address like <see cref="ScanBranch(IntPtr, int, string, int, int)"/>, but
    ///     returns <see langword="false"/> instead of throwing when the game, the module, a read or the match fails.
    /// </summary>
    /// <remarks>
    ///     A wrong argument still throws, like a signature with half a hex pair.
    /// </remarks>
    /// <param name="address">The target of the call or jump at the match plus the offset. <see cref="IntPtr.Zero"/> when the scan failed.</param>
    /// <param name="start">The address of the 1st byte to search.</param>
    /// <param name="size">The number of bytes to search.</param>
    /// <param name="signature">The signature, like <c>48 8B 05 ?? ?? ?? ??</c>.</param>
    /// <param name="offset">The number of bytes from the match to the 4-byte operand of the call or jump.</param>
    /// <param name="tail">The number of bytes from the start of the operand to the end of the instruction, 4 or more.</param>
    /// <returns>
    ///     <see langword="true"/> when the scan worked.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="signature"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="size"/> is negative or <paramref name="tail"/> is less than 4.
    /// </exception>
    /// <exception cref="FormatException">
    ///     The signature isn't hex pairs and wildcards.
    /// </exception>
    public bool TryScanBranch(out IntPtr address, IntPtr start, int size, string signature, int offset = 0, int tail = 4)
    {
        ThrowIfBelowOperand(tail);
        var range = ToRange(start, size);
        var pattern = ScanPattern.Parse(signature);

        address = IntPtr.Zero;

        return TryFirst(range, pattern, offset, OperandRead.Branch(tail), out address);
    }

    /// <summary>
    ///     Reads the global that an instruction like <c>48 8B 05</c> points at.
    /// </summary>
    /// <remarks>
    ///     On x64 the operand is relative to the end of the instruction. On x86 it is the address itself.
    /// </remarks>
    /// <param name="address">The address of the 4-byte operand of the instruction.</param>
    /// <param name="tail">The number of bytes from the start of the operand to the end of the instruction, 4 or more.</param>
    /// <returns>
    ///     The address of the global.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="tail"/> is less than 4.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The read failed.
    /// </exception>
    public IntPtr ReadGlobal(IntPtr address, int tail = 4)
    {
        ThrowIfBelowOperand(tail);

        return (IntPtr)Remote.ReadRelativeAddress((Address)address, tail).Unwrap();
    }

    /// <summary>
    ///     Reads the target of a call or jump like <c>E8</c>.
    /// </summary>
    /// <param name="address">The address of the 4-byte operand of the call or jump.</param>
    /// <param name="tail">The number of bytes from the start of the operand to the end of the instruction, 4 or more.</param>
    /// <returns>
    ///     The address of the target.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="tail"/> is less than 4.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The read failed.
    /// </exception>
    public IntPtr ReadBranch(IntPtr address, int tail = 4)
    {
        ThrowIfBelowOperand(tail);

        return (IntPtr)Remote.ReadDisplacementAddress((Address)address, tail).Unwrap();
    }

    // Count the tail from the start of the 4-byte operand, so an instruction can't end before its operand does.
    private static void ThrowIfBelowOperand(int tail)
    {
        if (tail < sizeof(int))
        {
            throw new ArgumentOutOfRangeException(nameof(tail), tail, SR.ScanTailBelowOperand);
        }
    }

    private static MemoryRange ToRange(IntPtr start, int size)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(size);

        var first = (Address)start;

        // Search nothing in a range that wraps past the top of the address space, because the region list of the memory
        // overflows there and the top of the address space doesn't have any memory of the game.
        return first.Value > ulong.MaxValue - (ulong)size ? new(first, 0) : new(first, (ulong)size);
    }

    // Return null without a match, so each caller throws with the place it searched.
    private IntPtr? First(MemoryRange range, ScanPattern pattern, int offset, OperandRead? operand)
    {
        using var match = MemoryScan.ScanRegions(Remote, range, pattern).Unwrap().GetEnumerator();
        if (!match.MoveNext())
        {
            return null;
        }

        var address = match.Current + offset;

        return (IntPtr)(operand is { } read ? read.Read(Remote, address).Unwrap() : address);
    }

    // List the readable memory before the 1st match, so a failed list throws at the call and not in the foreach of the
    // script.
    private IEnumerable<IntPtr> All(MemoryRange range, ScanPattern pattern, int offset, OperandRead? operand)
    {
        return Resolve(MemoryScan.ScanRegions(Remote, range, pattern).Unwrap(), offset, operand);
    }

    private IEnumerable<IntPtr> Resolve(IEnumerable<Address> matches, int offset, OperandRead? operand)
    {
        using var match = matches.GetEnumerator();

        // Check before each read, so a foreach of the script ends instead of throwing once the game process changed.
        while (!IsClosed && match.MoveNext())
        {
            var address = match.Current + offset;
            if (operand is not { } read)
            {
                yield return (IntPtr)address;
            }
            else if (read.Read(Remote, address).TryUnwrap(out var target, out _))
            {
                yield return (IntPtr)target;
            }
        }
    }

    private bool TryFirst(MemoryRange range, ScanPattern pattern, int offset, OperandRead? operand, out IntPtr address)
    {
        address = IntPtr.Zero;
        if (IsClosed || !MemoryScan.ScanRegions(Remote, range, pattern).TryUnwrap(out var matches, out _))
        {
            return false;
        }

        using var match = matches.GetEnumerator();
        if (!match.MoveNext())
        {
            return false;
        }

        var found = match.Current + offset;
        if (operand is { } read && !read.Read(Remote, found).TryUnwrap(out found, out _))
        {
            return false;
        }

        address = (IntPtr)found;

        return true;
    }

    /// <summary>
    ///     Reads the address that the operand at a match references, like the global of <see cref="ScanGlobal(string, int, int)"/>
    ///     or the target of <see cref="ScanBranch(string, int, int)"/>.
    /// </summary>
    /// <param name="isBranch">Whether the operand is the distance of a call or jump instead of the operand of a global.</param>
    /// <param name="tail">The number of bytes from the start of the operand to the end of the instruction.</param>
    private readonly struct OperandRead(
        bool isBranch,
        int tail)
    {
        public static OperandRead Branch(int tail)
        {
            return new(isBranch: true, tail);
        }

        public static OperandRead Global(int tail)
        {
            return new(isBranch: false, tail);
        }

        public Result<Address> Read(IMemoryReader reader, Address operand)
        {
            return isBranch ? reader.ReadDisplacementAddress(operand, tail) : reader.ReadRelativeAddress(operand, tail);
        }
    }
}
