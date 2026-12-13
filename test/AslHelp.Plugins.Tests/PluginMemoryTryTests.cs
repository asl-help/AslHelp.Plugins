using LiveSplit.ComponentUtil;
using NUnit.Framework;
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace AslHelp.Plugins.Tests;

// Read and write the memory of the test process, which the plugin opens like a game.
public sealed class PluginMemoryTryTests
{
    private NativeBlocks _blocks = new();
    private Process? _game;
    private FakeScriptHost _host = new();
    private FakePlugin? _plugin;

    [SetUp]
    public void SetUp()
    {
        _blocks = new();
        _game = Process.GetCurrentProcess();
        _host = new() { Game = _game };
        _plugin = new(_host);
        _plugin.Initialize();
    }

    [TearDown]
    public void TearDown()
    {
        _plugin?.Shutdown();
        _game?.Dispose();
        _blocks.Dispose();
    }

    // Every start form reaches the MZ of the executable, like the forms of Read.
    [Test]
    public void TryRead_ThroughEveryStartForm_ReadsTheValue()
    {
        var memory = _plugin!.Memory;
        var main = memory.MainModule;

        using (Assert.EnterMultipleScope())
        {
            Assert.That((memory.TryRead(out ushort value, 0), value), Is.EqualTo((true, (ushort)0x5A4D)));
            Assert.That((memory.TryRead(out value, main.Name, 0), value), Is.EqualTo((true, (ushort)0x5A4D)));
            Assert.That((memory.TryRead(out value, main, 0), value), Is.EqualTo((true, (ushort)0x5A4D)));
            Assert.That((memory.TryRead(out value, main.Base), value), Is.EqualTo((true, (ushort)0x5A4D)));
        }
    }

    // A module that isn't loaded, a null pointer on the path and an address that doesn't read all return false with the default.
    [Test]
    public void TryRead_AModuleOrAPathThatFails_ReturnsFalseAndTheDefault()
    {
        var memory = _plugin!.Memory;
        var root = _blocks.AllocatePointer(IntPtr.Zero);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((memory.TryRead(out int value, "missing.dll", 0), value), Is.EqualTo((false, 0)));
            Assert.That((memory.TryRead(out value, root, 8), value), Is.EqualTo((false, 0)));
            Assert.That((memory.TryRead(out value, new IntPtr(0x10)), value), Is.EqualTo((false, 0)));
        }
    }

    // A wrong argument is a mistake in the script, so it throws like the read without Try.
    [Test]
    public void TryReadAndTryReadArray_AWrongArgument_Throw()
    {
        var memory = _plugin!.Memory;
        var block = _blocks.AllocateZeroed(8);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => memory.TryRead(out int _, 0, null!), Throws.ArgumentNullException);
            Assert.That(() => memory.TryRead(out int _, (string)null!, 0), Throws.ArgumentNullException);
            Assert.That(() => memory.TryRead(out IntPtr _, block), Throws.InvalidOperationException.With.Message.Contains("Memory.ReadPointer"));
            Assert.That(() => memory.TryReadArray(out int[]? _, -1, block), Throws.TypeOf<ArgumentOutOfRangeException>());
        }
    }

    // A memory of a game process that changed returns false instead of throwing the closed error.
    [Test]
    public void TryRead_AfterTheGameProcessChanged_ReturnsFalse()
    {
        var memory = _plugin!.Memory;
        var block = _blocks.Allocate(BitConverter.GetBytes(5));
        using var next = Process.GetCurrentProcess();
        _host.Game = next;
        _plugin.Update();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(memory.TryRead(out int _, block), Is.False);
            Assert.That(memory.TryRead(out int _, 0), Is.False);
            Assert.That(memory.TryScan(out _, "4D 5A"), Is.False);
        }
    }

    [Test]
    public void TryReadArrayAndTryReadString_APath_ReadTheValues()
    {
        var memory = _plugin!.Memory;
        var block = _blocks.Allocate([1, 0, 0, 0, 2, 0, 0, 0, .. Encoding.Unicode.GetBytes("hp")]);
        var root = _blocks.AllocatePointer(block);

        bool readArray = memory.TryReadArray(out int[]? values, 2, root, 0);
        bool readString = memory.TryReadString(out string? text, 2, ReadStringType.UTF16, root, 8);
        bool failedString = memory.TryReadString(out string? missing, 2, ReadStringType.UTF16, "missing.dll", 0);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((readArray, values), Is.EqualTo((true, (int[])[1, 2])));
            Assert.That((readString, text), Is.EqualTo((true, "hp")));
            Assert.That((failedString, missing), Is.EqualTo((false, (string?)null)));
        }
    }

    // TryReadPointer reads the pointer at the end of the path and TryDeref returns the end itself.
    [Test]
    public void TryReadPointerAndTryDeref_APath_ReturnThePointerAndTheEnd()
    {
        var memory = _plugin!.Memory;
        var target = _blocks.AllocateZeroed(8);
        var block = _blocks.AllocateZeroed(16);
        Marshal.WriteIntPtr(block, 8, target);
        var root = _blocks.AllocatePointer(block);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((memory.TryReadPointer(out var pointer, root, 8), pointer), Is.EqualTo((true, target)));
            Assert.That((memory.TryDeref(out var end, root, 8), end), Is.EqualTo((true, block + 8)));
            Assert.That((memory.TryDeref(out end, "missing.dll", 0), end), Is.EqualTo((false, IntPtr.Zero)));
        }
    }

    [Test]
    public void TryWriteAndTryWriteArray_APathThatWorksAndOneThatFails_ReturnWhetherTheyWrote()
    {
        var memory = _plugin!.Memory;
        var block = _blocks.AllocateZeroed(16);
        var root = _blocks.AllocatePointer(block);

        bool wrote = memory.TryWrite(1234, root, 8);
        bool wroteArray = memory.TryWriteArray(new short[] { 5, 6 }, block);
        bool failed = memory.TryWrite(1, new IntPtr(0x10));
        bool failedArray = memory.TryWriteArray([1], "missing.dll", 0);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((wrote, wroteArray, failed, failedArray), Is.EqualTo((true, true, false, false)));
            Assert.That(Marshal.ReadInt32(block, 8), Is.EqualTo(1234));
            Assert.That(Marshal.ReadInt32(block), Is.EqualTo(0x00060005));
        }
    }

    // The MZ starts the main module. A module that isn't loaded and a signature that isn't there return false.
    [Test]
    public void TryScan_AMatchAModuleThatIsntLoadedAndNoMatch_ReturnWhetherItMatched()
    {
        var memory = _plugin!.Memory;
        var main = memory.MainModule;
        var block = _blocks.Allocate([1, 2, 3, 4]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((memory.TryScan(out var found, "4D 5A", 1), found), Is.EqualTo((true, main.Base + 1)));
            Assert.That((memory.TryScan(out found, main.Name, "4D 5A"), found), Is.EqualTo((true, main.Base)));
            Assert.That((memory.TryScan(out found, "missing.dll", "4D 5A"), found), Is.EqualTo((false, IntPtr.Zero)));
            Assert.That((memory.TryScan(out found, block, 4, "05 06"), found), Is.EqualTo((false, IntPtr.Zero)));
            Assert.That(() => memory.TryScan(out _, "4D 5"), Throws.TypeOf<FormatException>());
        }
    }
}
