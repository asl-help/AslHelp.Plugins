using LiveSplit.ComponentUtil;
using NUnit.Framework;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace AslHelp.Plugins.Tests;

// Read the memory of the test process, which the plugin opens like a game.
public sealed class PluginMemoryTests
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

    // The path reads the pointer in the root block and adds 8, like a DeepPointer of LiveSplit.
    [Test]
    public void Read_APathFromAnAddress_ReadsThroughThePointer()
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
            Assert.That(_plugin!.Memory.ReadPointer(root, 8), Is.EqualTo(target));
            Assert.That(_plugin.Memory.ReadPointer(block + 8), Is.EqualTo(target));
        }
    }

    // A module that isn't loaded fails with its name, so the script author sees which module to wait for.
    [Test]
    public void Read_InAModuleThatIsntLoaded_ThrowsWithTheName()
    {
        Assert.That(
            () => _plugin!.Memory.Read<int>("missing.dll", 0),
            Throws.InvalidOperationException.With.Message.EqualTo(SR.FormatModuleNotFound("missing.dll")));
    }

    // Deref returns the address at the end of the path without a read there, like the end of a DeepPointer of LiveSplit.
    [Test]
    public void Deref_APath_ReturnsTheAddressAtTheEnd()
    {
        var block = _blocks.AllocateZeroed(16);
        var root = _blocks.AllocatePointer(block);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_plugin!.Memory.Deref(root, 8), Is.EqualTo(block + 8));
            Assert.That(_plugin.Memory.Deref(root), Is.EqualTo(root));
        }
    }

    // Every form with a path starts in the main module, in a module by name, in a module or at an address.
    [Test]
    public void Read_ThroughEveryStartForm_ReadsTheSameValue()
    {
        var main = _plugin!.Memory.MainModule;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_plugin.Memory.Read<ushort>(0), Is.EqualTo(0x5A4D));
            Assert.That(_plugin.Memory.Read<ushort>(main.Name, 0), Is.EqualTo(0x5A4D));
            Assert.That(_plugin.Memory.Read<ushort>(main, 0), Is.EqualTo(0x5A4D));
            Assert.That(_plugin.Memory.Read<ushort>(main.Base), Is.EqualTo(0x5A4D));
        }
    }

    // A write goes through the same pointer path as a read, so the read gets the written value back.
    [Test]
    public void Write_ThroughAPathAndAnAddress_WritesTheValue()
    {
        var block = _blocks.AllocateZeroed(16);
        var root = _blocks.AllocatePointer(block);

        _plugin!.Memory.Write(1234, root, 8);
        _plugin.Memory.Write<short>(-2, block + 2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Marshal.ReadInt32(block, 8), Is.EqualTo(1234));
            Assert.That(Marshal.ReadInt16(block, 2), Is.EqualTo(-2));
            Assert.That(Marshal.ReadInt32(block, 4), Is.Zero);
        }
    }

    [Test]
    public void WriteArray_ThroughAPathAndAnAddress_WritesTheValuesInOrder()
    {
        var block = _blocks.AllocateZeroed(16);
        var root = _blocks.AllocatePointer(block);

        _plugin!.Memory.WriteArray([1, 2], root, 0);
        _plugin.Memory.WriteArray(new byte[] { 3, 4 }, block + 8);

        Assert.That(_plugin.Memory.ReadArray<byte>(10, block), Is.EqualTo(new byte[] { 1, 0, 0, 0, 2, 0, 0, 0, 3, 4 }));
    }

    // An empty array writes nothing, like a read of length 0 reads nothing.
    [Test]
    public void WriteArray_AnEmptyArray_WritesNothing()
    {
        var block = _blocks.Allocate([1, 2]);

        _plugin!.Memory.WriteArray<byte>([], block);

        Assert.That(_plugin.Memory.ReadArray<byte>(2, block), Is.EqualTo(new byte[] { 1, 2 }));
    }

    [Test]
    public void WriteArray_WithoutValuesModuleOrOffsets_ThrowsArgumentNull()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => _plugin!.Memory.WriteArray<int>(null!, 0), Throws.ArgumentNullException);
            Assert.That(() => _plugin!.Memory.WriteArray([1], (PluginModule)null!, 0), Throws.ArgumentNullException);
            Assert.That(() => _plugin!.Memory.WriteArray([1], IntPtr.Zero, null!), Throws.ArgumentNullException);
        }
    }

    // The error of the memory has the address, like a failed read.
    [Test]
    public void WriteAndWriteArray_AnUnwritableAddress_ThrowWithTheAddress()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => _plugin!.Memory.Write(1, new IntPtr(0x10)), Throws.InvalidOperationException.With.Message.Contains("0x10"));
            Assert.That(
                () => _plugin!.Memory.WriteArray([1], new IntPtr(0x10)),
                Throws.InvalidOperationException.With.Message.Contains("0x10"));
            Assert.That(
                () => _plugin!.Memory.Write(1, "missing.dll", 0),
                Throws.InvalidOperationException.With.Message.EqualTo(SR.FormatModuleNotFound("missing.dll")));
        }
    }

    // The length counts values, not bytes.
    [Test]
    public void ReadArray_FourInts_ReturnsThemInOrder()
    {
        var block = _blocks.Allocate([1, 0, 0, 0, 2, 0, 0, 0, 3, 0, 0, 0, 4, 0, 0, 0]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_plugin!.Memory.ReadArray<int>(4, block), Is.EqualTo([1, 2, 3, 4]));
            Assert.That(_plugin.Memory.ReadArray<int>(4, _blocks.AllocatePointer(block), 0), Is.EqualTo([1, 2, 3, 4]));
        }
    }

    // UTF8 counts bytes, é takes 2 of them and the string ends at the 0.
    [Test]
    public void ReadString_WithUtf8_ReadsUpToLengthBytes()
    {
        var block = _blocks.Allocate([.. Encoding.UTF8.GetBytes("hé"), 0, (byte)'x']);

        Assert.That(_plugin!.Memory.ReadString(5, ReadStringType.UTF8, block), Is.EqualTo("hé"));
    }

    // UTF16 counts chars, so 4 reads 8 bytes where the numBytes of LiveSplit would stop after 2 chars.
    [Test]
    public void ReadString_WithUtf16_CountsLengthInChars()
    {
        var block = _blocks.Allocate(Encoding.Unicode.GetBytes("abcd"));

        Assert.That(_plugin!.Memory.ReadString(4, ReadStringType.UTF16, block), Is.EqualTo("abcd"));
    }

    // ASCII reads 1 byte per char, so the 2 bytes of a UTF-8 é read as 2 chars.
    [Test]
    public void ReadString_WithAscii_ReadsOneBytePerChar()
    {
        var block = _blocks.Allocate(Encoding.UTF8.GetBytes("é"));

        Assert.That(_plugin!.Memory.ReadString(2, ReadStringType.ASCII, block), Has.Length.EqualTo(2));
    }

    // The 2nd byte is 0, so AutoDetect reads UTF-16 and counts the length in chars.
    [Test]
    public void ReadString_WithAutoDetectOnUtf16Bytes_ReadsUtf16()
    {
        var block = _blocks.Allocate(Encoding.Unicode.GetBytes("hp"));

        Assert.That(_plugin!.Memory.ReadString(2, ReadStringType.AutoDetect, block), Is.EqualTo("hp"));
    }

    // The 2nd byte isn't 0, so AutoDetect reads UTF-8.
    [Test]
    public void ReadString_WithAutoDetectOnUtf8Bytes_ReadsUtf8()
    {
        var block = _blocks.Allocate([.. Encoding.UTF8.GetBytes("hé"), 0]);

        Assert.That(_plugin!.Memory.ReadString(4, ReadStringType.AutoDetect, block), Is.EqualTo("hé"));
    }

    // A cast number isn't a type LiveSplit has, so the read throws instead of picking an encoding.
    [Test]
    public void ReadString_WithAnUndefinedType_ThrowsArgumentOutOfRange()
    {
        var block = _blocks.Allocate([1, 2, 3, 4]);

        Assert.That(
            () => _plugin!.Memory.ReadString(4, (ReadStringType)7, block),
            Throws.TypeOf<ArgumentOutOfRangeException>().With.Message.Contains("Unknown ReadStringType 7."));
    }

    // Offset 0 of the main module, the main module by name and its address all reach the MZ of the executable.
    [Test]
    public void ReadString_ThroughEveryLocationForm_ReadsTheSameString()
    {
        var main = _plugin!.Memory.MainModule;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_plugin.Memory.ReadString(2, ReadStringType.ASCII, 0), Is.EqualTo("MZ"));
            Assert.That(_plugin.Memory.ReadString(2, ReadStringType.ASCII, main.Name, 0), Is.EqualTo("MZ"));
            Assert.That(_plugin.Memory.ReadString(2, ReadStringType.ASCII, main, 0), Is.EqualTo("MZ"));
            Assert.That(_plugin.Memory.ReadString(2, ReadStringType.ASCII, main.Base), Is.EqualTo("MZ"));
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

    // Each offset after the 1st follows the next pointer, so 2 hops reach the value behind the 2nd pointer.
    [Test]
    public void Read_APathOf2Pointers_ReadsBehindTheSecond()
    {
        var block = _blocks.AllocateZeroed(16);
        Marshal.WriteInt32(block, 8, 1234);
        var middle = _blocks.AllocatePointer(block);
        var root = _blocks.AllocatePointer(middle);

        Assert.That(_plugin!.Memory.Read<int>(root, 0, 8), Is.EqualTo(1234));
    }

    // The size of a pointer depends on the game, so a read or a write of a pointer type throws instead of using the size of LiveSplit.
    [Test]
    public void ReadAndWrite_APointerType_ThrowWithReadPointer()
    {
        var block = _blocks.AllocateZeroed(8);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                () => _plugin!.Memory.Read<IntPtr>(block),
                Throws.InvalidOperationException.With.Message.EqualTo(SR.FormatPointerTypeUnsupported("IntPtr")));
            Assert.That(() => _plugin!.Memory.Write(block, 0x64), Throws.InvalidOperationException.With.Message.Contains("Memory.ReadPointer"));
            Assert.That(
                () => _plugin!.Memory.WriteArray([UIntPtr.Zero], block),
                Throws.InvalidOperationException.With.Message.Contains("Memory.ReadPointer"));
            Assert.That(() => _plugin!.Memory.ReadArray<IntPtr>(1, block), Throws.InvalidOperationException);
        }
    }

    // The arguments fail before the game, so a path without offsets throws ArgumentNullException also without a game.
    [Test]
    public void Read_WithoutOffsets_ThrowsArgumentNullBeforeTheGame()
    {
        Assert.That(() => _plugin!.Memory.Read<int>(0, null!), Throws.ArgumentNullException);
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
            Assert.That(_plugin.Memory.ReadString(0, ReadStringType.UTF8, block), Is.Empty);
            Assert.That(_plugin.Memory.ReadString(0, ReadStringType.UTF16, block), Is.Empty);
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
            Assert.That(() => _plugin!.Memory.ReadArray<int>(-1, 0), Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(() => _plugin!.Memory.ReadString(-1, ReadStringType.UTF8, block), Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(() => _plugin!.Memory.ReadString(-1, ReadStringType.UTF16, 0), Throws.TypeOf<ArgumentOutOfRangeException>());
        }
    }

    // A string without a 0 in its length takes every unit. A cut multi-byte char doesn't throw.
    [Test]
    public void ReadString_WithoutATerminator_ReadsTheWholeLength()
    {
        var block = _blocks.Allocate([.. Encoding.UTF8.GetBytes("abé")]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_plugin!.Memory.ReadString(4, ReadStringType.UTF8, block), Is.EqualTo("abé"));
            Assert.That(_plugin.Memory.ReadString(3, ReadStringType.UTF8, block), Does.StartWith("ab").And.Length.EqualTo(3));
        }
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
    public void Modules_ANameInAnotherCase_FindsTheModule()
    {
        var module = _plugin!.Memory.Modules["KERNEL32.DLL"];

        Assert.That(module.Name, Is.EqualTo("kernel32.dll").IgnoreCase);
    }

    // A found module stays cached, so a read in each tick doesn't list every module again.
    [Test]
    public void Modules_TwiceByName_ReturnsTheSameModule()
    {
        var module = _plugin!.Memory.Modules["kernel32.dll"];

        Assert.That(_plugin.Memory.Modules["KERNEL32.DLL"], Is.SameAs(module));
    }

    // The message has the name, so a typo shows.
    [Test]
    public void Modules_NotLoaded_ThrowsWithTheName()
    {
        Assert.That(
            () => _plugin!.Memory.Modules["missing.dll"],
            Throws.InvalidOperationException.With.Message.EqualTo("Module missing.dll isn't loaded."));
    }

    // A foreach lists the modules of the process, with the executable 1st like Windows lists it.
    [Test]
    public void Modules_InAForeach_ListsTheLoadedModules()
    {
        string[] names = [.. _plugin!.Memory.Modules.Select(static module => module.Name.ToUpperInvariant())];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(names, Does.Contain("KERNEL32.DLL"));
            Assert.That(names[0], Is.EqualTo(_plugin.Memory.MainModule.Name.ToUpperInvariant()));
        }
    }

    // The main module comes from the list, so it shares its file hash with Modules by name.
    [Test]
    public void MainModule_AndModulesByName_AreTheSameModule()
    {
        var main = _plugin!.Memory.MainModule;

        Assert.That(_plugin.Memory.Modules[main.Name], Is.SameAs(main));
    }

    // The lookups that return a bool don't throw: not for a module that isn't loaded and not after the process changed.
    [Test]
    public void ModulesTryGetValueAndContainsKey_AMissingModuleOrAChangedProcess_ReturnFalse()
    {
        var modules = _plugin!.Memory.Modules;
        bool found = modules.TryGetValue("KERNEL32.DLL", out var kernel32);
        bool sameAsByName = ReferenceEquals(kernel32, modules["kernel32.dll"]);
        bool missing = modules.TryGetValue("missing.dll", out var none);
        bool containsMissing = modules.ContainsKey("missing.dll");

        using var next = Process.GetCurrentProcess();
        _host.Game = next;
        _plugin.Update();

        using (Assert.EnterMultipleScope())
        {
            Assert.That((found, sameAsByName), Is.EqualTo((true, true)));
            Assert.That((missing, none, containsMissing), Is.EqualTo((false, (PluginModule?)null, false)));
            Assert.That(modules.TryGetValue("user32.dll", out _), Is.False);
            Assert.That(modules.ContainsKey("user32.dll"), Is.False);
        }
    }

    // A module of a list is the module of a lookup by name, so its file is hashed once.
    [Test]
    public void Modules_InAForeachAndByName_AreTheSameModules()
    {
        var modules = _plugin!.Memory.Modules;

        var listed = modules.First(static module => string.Equals(module.Name, "kernel32.dll", StringComparison.OrdinalIgnoreCase));
        var listedAgain = modules.First(static module => string.Equals(module.Name, "kernel32.dll", StringComparison.OrdinalIgnoreCase));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(modules["kernel32.dll"], Is.SameAs(listed));
            Assert.That(listedAgain, Is.SameAs(listed));
        }
    }

    [Test]
    public void PointerSize_OfTheOwnProcess_IsTheSizeOfAnIntPtr()
    {
        Assert.That(_plugin!.Memory.PointerSize, Is.EqualTo(IntPtr.Size));
    }
}
