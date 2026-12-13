using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace AslHelp.Plugins.Tests;

/// <summary>
///     Provides blocks of unmanaged memory in the test process, which a test writes and the plugin reads like game memory.
/// </summary>
internal sealed class NativeBlocks : IDisposable
{
    private readonly List<IntPtr> _blocks = [];

    /// <summary>
    ///     Allocates a block with the given bytes.
    /// </summary>
    /// <param name="bytes">The bytes of the block.</param>
    /// <returns>
    ///     The address of the block.
    /// </returns>
    public IntPtr Allocate(params byte[] bytes)
    {
        var block = Marshal.AllocHGlobal(bytes.Length);
        _blocks.Add(block);
        Marshal.Copy(bytes, 0, block, bytes.Length);

        return block;
    }

    /// <summary>
    ///     Allocates a block of 0 bytes with the given size.
    /// </summary>
    /// <param name="size">The size of the block in bytes.</param>
    /// <returns>
    ///     The address of the block.
    /// </returns>
    public IntPtr AllocateZeroed(int size)
    {
        return Allocate(new byte[size]);
    }

    /// <summary>
    ///     Allocates a block with a pointer to another address, the 1st hop of a pointer path.
    /// </summary>
    /// <param name="target">The address the pointer points at.</param>
    /// <returns>
    ///     The address of the block.
    /// </returns>
    public IntPtr AllocatePointer(IntPtr target)
    {
        var block = AllocateZeroed(IntPtr.Size);
        Marshal.WriteIntPtr(block, target);

        return block;
    }

    /// <summary>
    ///     Frees every block.
    /// </summary>
    public void Dispose()
    {
        foreach (var block in _blocks)
        {
            Marshal.FreeHGlobal(block);
        }

        _blocks.Clear();
    }
}
