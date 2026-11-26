using NUnit.Framework;
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace AslHelp.Plugins.Tests;

// Read the memory of the test process, which the plugin opens like a game.
public sealed class PluginMemoryTests
{
    private NativeBlocks _blocks = new();
    private Process? _game;
    private FakePlugin? _plugin;

    [SetUp]
    public void SetUp()
    {
        _blocks = new();
        _game = Process.GetCurrentProcess();
        _plugin = new(new FakeScriptHost { Game = _game });
        _plugin.Initialize();
    }

    [TearDown]
    public void TearDown()
    {
        _plugin?.Shutdown();
        _game?.Dispose();
        _blocks.Dispose();
    }

    // The path reads the pointer in the root block and adds 8, like a watcher.
    [Test]
    public void Read_APointerPath_ReadsTheValue()
    {
        var block = _blocks.AllocateZeroed(16);
        Marshal.WriteInt32(block, 8, 1234);
        var root = _blocks.AllocatePointer(block);

        Assert.That(_plugin!.Memory.Read<int>(root, 8), Is.EqualTo(1234));
    }

    // The error of the memory has the address, so the script author sees which hop failed.
    [Test]
    public void Read_AnUnreadableAddress_ThrowsWithTheAddress()
    {
        Assert.That(() => _plugin!.Memory.Read<int>(new IntPtr(0x10)), Throws.InvalidOperationException.With.Message.Contains("0x10"));
    }

    // ReadPointer reads the pointer at the end of the path and Deref returns the address of that pointer.
    [Test]
    public void ReadPointer_AtTheEndOfAPath_ReturnsThePointer()
    {
        var target = _blocks.AllocateZeroed(8);
        var block = _blocks.AllocateZeroed(16);
        Marshal.WriteIntPtr(block, 8, target);
        var root = _blocks.AllocatePointer(block);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_plugin!.Memory.ReadPointer(root, 8), Is.EqualTo(target));
            Assert.That(_plugin.Memory.Deref(root, 8), Is.EqualTo(block + 8));
        }
    }

    // Deref only reads for an offset, so 0 offsets return the start even when nothing is readable there.
    [Test]
    public void Deref_WithoutOffsets_ReturnsTheAddressUnread()
    {
        Assert.That(_plugin!.Memory.Deref(new IntPtr(0x10)), Is.EqualTo(new IntPtr(0x10)));
    }

    // The length counts values, not bytes.
    [Test]
    public void ReadArray_FourInts_ReturnsThemInOrder()
    {
        var block = _blocks.Allocate([1, 0, 0, 0, 2, 0, 0, 0, 3, 0, 0, 0, 4, 0, 0, 0]);

        Assert.That(_plugin!.Memory.ReadArray<int>(4, block), Is.EqualTo([1, 2, 3, 4]));
    }

    // ReadString counts bytes and ReadStringUtf16 counts chars. Both stop at the terminator.
    [Test]
    public void ReadString_AndReadStringUtf16_ReadTheirEncoding()
    {
        var utf8 = _blocks.Allocate([.. Encoding.UTF8.GetBytes("hé"), 0, (byte)'x']);
        var utf16 = _blocks.Allocate([.. Encoding.Unicode.GetBytes("hp"), 0, 0, (byte)'x', 0]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_plugin!.Memory.ReadString(5, utf8), Is.EqualTo("hé"));
            Assert.That(_plugin.Memory.ReadStringUtf16(4, utf16), Is.EqualTo("hp"));
        }
    }

    // A negative offset after a pointer reads before the address the pointer points at.
    [Test]
    public void Read_ANegativeOffsetInThePath_ReadsBeforeThePointer()
    {
        var block = _blocks.AllocateZeroed(16);
        Marshal.WriteInt32(block, 4, 1234);
        var root = _blocks.AllocatePointer(block + 12);

        Assert.That(_plugin!.Memory.Read<int>(root, -8), Is.EqualTo(1234));
    }

    // The 2nd hop reads a null pointer, so the read throws instead of returning a value from near address 0.
    [Test]
    public void Read_ANullPointerInThePath_Throws()
    {
        var block = _blocks.AllocateZeroed(16);
        var root = _blocks.AllocatePointer(block);

        Assert.That(() => _plugin!.Memory.Read<int>(root, 0, 8), Throws.InvalidOperationException);
    }

    // A length of 0 reads nothing, so the array and the string come back empty.
    [Test]
    public void ReadArrayAndReadString_ALengthOfZero_ReturnEmpty()
    {
        var block = _blocks.Allocate([1, 2, 3, 4]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_plugin!.Memory.ReadArray<int>(0, block), Is.Empty);
            Assert.That(_plugin.Memory.ReadString(0, block), Is.Empty);
            Assert.That(_plugin.Memory.ReadStringUtf16(0, block), Is.Empty);
        }
    }

    // Every form with a length throws ArgumentOutOfRangeException for a negative length.
    [Test]
    public void ReadArrayAndReadString_ANegativeLength_ThrowArgumentOutOfRange()
    {
        var block = _blocks.Allocate([1, 2, 3, 4]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => _plugin!.Memory.ReadArray<int>(-1, block), Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(() => _plugin!.Memory.ReadString(-1, block), Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(() => _plugin!.Memory.ReadStringUtf16(-1, block), Throws.TypeOf<ArgumentOutOfRangeException>());
        }
    }

    // A string without a 0 in its length takes every unit. A cut multi-byte char doesn't throw.
    [Test]
    public void ReadString_WithoutATerminator_ReadsTheWholeLength()
    {
        var block = _blocks.Allocate([.. Encoding.UTF8.GetBytes("abé")]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_plugin!.Memory.ReadString(4, block), Is.EqualTo("abé"));
            Assert.That(_plugin.Memory.ReadString(3, block), Does.StartWith("ab").And.Length.EqualTo(3));
        }
    }

    // A number is an offset in the main module, so offset 0 reads the MZ of the executable.
    [Test]
    public void Read_ABaseOffset_ReadsFromTheMainModule()
    {
        Assert.That(_plugin!.Memory.Read<ushort>(0), Is.EqualTo(0x5A4D));
    }

    // Windows lists the executable 1st, so the main module is the one of Process.MainModule.
    [Test]
    public void MainModule_OfTheOwnProcess_IsTheExecutable()
    {
        var main = _game!.MainModule;

        var module = _plugin!.Memory.MainModule;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(module.Base, Is.EqualTo(main.BaseAddress));
            Assert.That(module.Size, Is.EqualTo(main.ModuleMemorySize));
            Assert.That(module.Name, Is.EqualTo(Path.GetFileName(main.FileName)).IgnoreCase);
            Assert.That(module.Path, Is.EqualTo(main.FileName).IgnoreCase);
        }
    }

    // A module name matches ignoring case, like a path on Windows.
    [Test]
    public void GetModule_ANameInAnotherCase_FindsTheModule()
    {
        var module = _plugin!.Memory.GetModule("KERNEL32.DLL");

        Assert.That(module.Name, Is.EqualTo("kernel32.dll").IgnoreCase);
    }

    // A found module stays cached, so a read in each tick doesn't list every module again.
    [Test]
    public void GetModule_TwiceByName_ReturnsTheSameModule()
    {
        var module = _plugin!.Memory.GetModule("kernel32.dll");

        Assert.That(_plugin.Memory.GetModule("KERNEL32.DLL"), Is.SameAs(module));
    }

    // The message has the name, so a typo shows.
    [Test]
    public void GetModule_NotLoaded_ThrowsWithTheName()
    {
        Assert.That(
            () => _plugin!.Memory.GetModule("missing.dll"),
            Throws.InvalidOperationException.With.Message.EqualTo("Module missing.dll isn't loaded."));
    }
}
