using LiveSplit.ComponentUtil;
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

    // The DeepPointer reads the pointer in the root block and adds 8, like in LiveSplit.
    [Test]
    public void Read_ADeepPointer_ReadsThroughThePointer()
    {
        var block = _blocks.AllocateZeroed(16);
        Marshal.WriteInt32(block, 8, 1234);
        var root = _blocks.AllocatePointer(block);

        Assert.That(_plugin!.Memory.Read<int>(new DeepPointer(root, 8)), Is.EqualTo(1234));
    }

    // The error of the memory has the address, so the script author sees which hop failed.
    [Test]
    public void Read_AnUnreadableAddress_ThrowsWithTheAddress()
    {
        Assert.That(() => _plugin!.Memory.Read<int>(new IntPtr(0x10)), Throws.InvalidOperationException.With.Message.Contains("0x10"));
    }

    // ReadPointer reads the pointer at the end of the path and at an address.
    [Test]
    public void ReadPointer_AtTheEndOfAPath_ReturnsThePointer()
    {
        var target = _blocks.AllocateZeroed(8);
        var block = _blocks.AllocateZeroed(16);
        Marshal.WriteIntPtr(block, 8, target);
        var root = _blocks.AllocatePointer(block);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_plugin!.Memory.ReadPointer(new DeepPointer(root, 8)), Is.EqualTo(target));
            Assert.That(_plugin.Memory.ReadPointer(block + 8), Is.EqualTo(target));
        }
    }

    // The message of a pointer path that doesn't resolve points at the pointers and the module.
    [Test]
    public void Read_ADeepPointerThatDoesntResolve_ThrowsWithThePointerReason()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                () => _plugin!.Memory.Read<int>(new DeepPointer("missing.dll", 0)),
                Throws.InvalidOperationException.With.Message.EqualTo(SR.PointerUnresolved));
            Assert.That(
                () => _plugin!.Memory.Read<int>(new DeepPointer(_blocks.AllocatePointer(IntPtr.Zero), 0)),
                Throws.InvalidOperationException.With.Message.EqualTo(SR.PointerUnresolved));
        }
    }

    // The length counts values, not bytes.
    [Test]
    public void ReadArray_FourInts_ReturnsThemInOrder()
    {
        var block = _blocks.Allocate([1, 0, 0, 0, 2, 0, 0, 0, 3, 0, 0, 0, 4, 0, 0, 0]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_plugin!.Memory.ReadArray<int>(block, 4), Is.EqualTo([1, 2, 3, 4]));
            Assert.That(_plugin.Memory.ReadArray<int>(new DeepPointer(block), 4), Is.EqualTo([1, 2, 3, 4]));
        }
    }

    // UTF8 counts bytes, é takes 2 of them and the string ends at the 0.
    [Test]
    public void ReadString_WithUtf8_ReadsUpToLengthBytes()
    {
        var block = _blocks.Allocate([.. Encoding.UTF8.GetBytes("hé"), 0, (byte)'x']);

        Assert.That(_plugin!.Memory.ReadString(block, ReadStringType.UTF8, 5), Is.EqualTo("hé"));
    }

    // UTF16 counts chars, so 4 reads 8 bytes where the numBytes of LiveSplit would stop after 2 chars.
    [Test]
    public void ReadString_WithUtf16_CountsLengthInChars()
    {
        var block = _blocks.Allocate(Encoding.Unicode.GetBytes("abcd"));

        Assert.That(_plugin!.Memory.ReadString(block, ReadStringType.UTF16, 4), Is.EqualTo("abcd"));
    }

    // ASCII reads 1 byte per char, so the 2 bytes of a UTF-8 é read as 2 chars.
    [Test]
    public void ReadString_WithAscii_ReadsOneBytePerChar()
    {
        var block = _blocks.Allocate(Encoding.UTF8.GetBytes("é"));

        Assert.That(_plugin!.Memory.ReadString(block, ReadStringType.ASCII, 2), Has.Length.EqualTo(2));
    }

    // The 2nd byte is 0, so AutoDetect reads UTF-16 and counts the length in chars.
    [Test]
    public void ReadString_WithAutoDetectOnUtf16Bytes_ReadsUtf16()
    {
        var block = _blocks.Allocate(Encoding.Unicode.GetBytes("hp"));

        Assert.That(_plugin!.Memory.ReadString(block, ReadStringType.AutoDetect, 2), Is.EqualTo("hp"));
    }

    // The 2nd byte isn't 0, so AutoDetect reads UTF-8.
    [Test]
    public void ReadString_WithAutoDetectOnUtf8Bytes_ReadsUtf8()
    {
        var block = _blocks.Allocate([.. Encoding.UTF8.GetBytes("hé"), 0]);

        Assert.That(_plugin!.Memory.ReadString(block, ReadStringType.AutoDetect, 4), Is.EqualTo("hé"));
    }

    // A cast number isn't a type LiveSplit has, so the read throws instead of picking an encoding.
    [Test]
    public void ReadString_WithAnUndefinedType_ThrowsArgumentOutOfRange()
    {
        var block = _blocks.Allocate([1, 2, 3, 4]);

        Assert.That(
            () => _plugin!.Memory.ReadString(block, (ReadStringType)7, 4),
            Throws.TypeOf<ArgumentOutOfRangeException>().With.Message.Contains("Unknown ReadStringType 7."));
    }

    // Offset 0 of the main module, the main module by name and its address all reach the MZ of the executable.
    [Test]
    public void ReadString_ThroughEveryLocationForm_ReadsTheSameString()
    {
        var main = _plugin!.Memory.MainModule;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_plugin.Memory.ReadString(new DeepPointer(0), ReadStringType.ASCII, 2), Is.EqualTo("MZ"));
            Assert.That(_plugin.Memory.ReadString(new DeepPointer(main.Name, 0), ReadStringType.ASCII, 2), Is.EqualTo("MZ"));
            Assert.That(_plugin.Memory.ReadString(main.Base, ReadStringType.ASCII, 2), Is.EqualTo("MZ"));
        }
    }

    // A negative offset after a pointer reads before the address the pointer points at.
    [Test]
    public void Read_ANegativeOffsetInThePath_ReadsBeforeThePointer()
    {
        var block = _blocks.AllocateZeroed(16);
        Marshal.WriteInt32(block, 4, 1234);
        var root = _blocks.AllocatePointer(block + 12);

        Assert.That(_plugin!.Memory.Read<int>(new DeepPointer(root, -8)), Is.EqualTo(1234));
    }

    // The 2nd hop reads a null pointer, so the read throws instead of returning a value from near address 0.
    [Test]
    public void Read_ANullPointerInThePath_Throws()
    {
        var block = _blocks.AllocateZeroed(16);
        var root = _blocks.AllocatePointer(block);

        Assert.That(() => _plugin!.Memory.Read<int>(new DeepPointer(root, 0, 8)), Throws.InvalidOperationException);
    }

    // A length of 0 reads nothing, so the array and the string come back empty.
    [Test]
    public void ReadArrayAndReadString_ALengthOfZero_ReturnEmpty()
    {
        var block = _blocks.Allocate([1, 2, 3, 4]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_plugin!.Memory.ReadArray<int>(block, 0), Is.Empty);
            Assert.That(_plugin.Memory.ReadString(block, ReadStringType.UTF8, 0), Is.Empty);
            Assert.That(_plugin.Memory.ReadString(block, ReadStringType.UTF16, 0), Is.Empty);
        }
    }

    // Every form with a length throws ArgumentOutOfRangeException for a negative length.
    [Test]
    public void ReadArrayAndReadString_ANegativeLength_ThrowArgumentOutOfRange()
    {
        var block = _blocks.Allocate([1, 2, 3, 4]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => _plugin!.Memory.ReadArray<int>(block, -1), Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(() => _plugin!.Memory.ReadArray<int>(new DeepPointer(block), -1), Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(() => _plugin!.Memory.ReadString(block, ReadStringType.UTF8, -1), Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(
                () => _plugin!.Memory.ReadString(new DeepPointer(block), ReadStringType.UTF16, -1),
                Throws.TypeOf<ArgumentOutOfRangeException>());
        }
    }

    // A string without a 0 in its length takes every unit. A cut multi-byte char doesn't throw.
    [Test]
    public void ReadString_WithoutATerminator_ReadsTheWholeLength()
    {
        var block = _blocks.Allocate([.. Encoding.UTF8.GetBytes("abé")]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_plugin!.Memory.ReadString(block, ReadStringType.UTF8, 4), Is.EqualTo("abé"));
            Assert.That(_plugin.Memory.ReadString(block, ReadStringType.UTF8, 3), Does.StartWith("ab").And.Length.EqualTo(3));
        }
    }

    // A DeepPointer with only a number starts in the main module, so offset 0 reads the MZ of the executable.
    [Test]
    public void Read_ADeepPointerInTheMainModule_ReadsFromTheMainModule()
    {
        Assert.That(_plugin!.Memory.Read<ushort>(new DeepPointer(0)), Is.EqualTo(0x5A4D));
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
