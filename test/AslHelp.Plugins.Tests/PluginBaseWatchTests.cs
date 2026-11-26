using AslHelp.Memory.Watching;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace AslHelp.Plugins.Tests;

// Watch blocks of the test process, which the plugin opens like a game.
public sealed class PluginBaseWatchTests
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

    // The root block points at the value block and the value is 8 bytes into it.
    [Test]
    public void Watch_AnAddressWithOffsets_ReadsThroughThePointer()
    {
        var (root, _) = AllocatePath(1234);

        Assert.That(_plugin!.Watch<int>(root, 8).Current, Is.EqualTo(1234));
    }

    // A number is an offset in the main module, so offset 0 reads the MZ of the executable.
    [Test]
    public void Watch_ABaseOffset_ReadsFromTheMainModule()
    {
        Assert.That(_plugin!.Watch<ushort>(0).Current, Is.EqualTo(0x5A4D));
    }

    // A module name matches ignoring case and offset 0 reads the MZ of that module.
    [Test]
    public void Watch_AModuleName_ReadsFromThatModule()
    {
        Assert.That(_plugin!.Watch<ushort>("KERNEL32.DLL", 0).Current, Is.EqualTo(0x5A4D));
    }

    // A missing module fails at once instead of giving a watcher that never reads.
    [Test]
    public void Watch_AModuleThatIsNotLoaded_ThrowsWithTheModule()
    {
        Assert.That(() => _plugin!.Watch<int>("missing.dll", 0), Throws.InvalidOperationException.With.Message.Contains("missing.dll"));
    }

    // The watcher reads on the ticks of the plugin, so a write only shows after Update.
    [Test]
    public void Watch_AValueThatChanges_SetsChangedAndOld()
    {
        var (root, block) = AllocatePath(1);
        var watcher = _plugin!.Watch<int>(root, 8);
        _ = watcher.Current;

        Marshal.WriteInt32(block, 8, 2);
        int beforeUpdate = watcher.Current;
        _plugin.Update();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(beforeUpdate, Is.EqualTo(1));
            Assert.That(watcher.Current, Is.EqualTo(2));
            Assert.That(watcher.Old, Is.EqualTo(1));
            Assert.That(watcher.Changed, Is.True);
        }
    }

    // A null pointer in the path is a failed read, which clears the values by default like any watcher of AslHelp.Memory.
    [Test]
    public void Watch_ANullHop_ClearsTheValue()
    {
        var (root, _) = AllocatePath(1234);
        var watcher = _plugin!.Watch<int>(root, 8);
        _ = watcher.Current;

        Marshal.WriteIntPtr(root, IntPtr.Zero);
        _plugin.Update();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(watcher.FailAction, Is.EqualTo(FailAction.Clear));
            Assert.That(watcher.Current, Is.Zero);
            Assert.That(watcher.Old, Is.Zero);
        }
    }

    // Watchers["hp"] = Watch<int>(...) is the only way to register, so MapTo writes current["hp"].
    [Test]
    public void Watch_RegisteredByName_MapsIntoCurrent()
    {
        var (root, _) = AllocatePath(1234);
        Dictionary<string, object?> current = [];

        _plugin!.Watchers["hp"] = _plugin.Watch<int>(root, 8);
        _plugin.Watchers.MapTo(current);

        Assert.That(current["hp"], Is.EqualTo(1234));
    }

    // The length counts bytes, é takes 2 of them and the string ends at the 0.
    [Test]
    public void WatchString_Utf8Bytes_CutsAtTheTerminator()
    {
        var block = _blocks.Allocate([.. Encoding.UTF8.GetBytes("hé"), 0, (byte)'x']);

        Assert.That(_plugin!.WatchString(5, block).Current, Is.EqualTo("hé"));
    }

    // UTF-16 reads chars, where the UTF-8 form stops at the 0 byte after the h.
    [Test]
    public void WatchStringUtf16_Utf16Chars_ReadsTheText()
    {
        var block = _blocks.Allocate([.. Encoding.Unicode.GetBytes("hp"), 0, 0]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_plugin!.WatchStringUtf16(3, block).Current, Is.EqualTo("hp"));
            Assert.That(_plugin.WatchString(6, block).Current, Is.EqualTo("h"));
        }
    }

    // The array compares its contents, so 1 changed element counts as a change.
    [Test]
    public void WatchArray_OneElementChanges_SetsChanged()
    {
        var block = _blocks.AllocateZeroed(16);
        var watcher = _plugin!.WatchArray<int>(4, block);
        _ = watcher.Current;

        Marshal.WriteInt32(block, 12, 5);
        _plugin.Update();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(watcher.Changed, Is.True);
            Assert.That(watcher.Current, Is.EqualTo([0, 0, 0, 5]));
        }
    }

    // Without a game there's nothing to read, so the message points the author at init {}.
    [Test]
    public void Watch_WithoutAGame_ThrowsWithNotConnected()
    {
        _host.Game = null;

        Assert.That(() => _plugin!.Watch<int>(0), Throws.InvalidOperationException.With.Message.EqualTo(SR.GameNotConnected));
    }

    // AslHelp.Memory can't read a type of the host size, so the watcher would stay at 0 without the throw.
    [Test]
    public void Watch_APointerType_ThrowsWithReadPointer()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => _plugin!.Watch<IntPtr>(0), Throws.InvalidOperationException.With.Message.EqualTo(SR.FormatWatchPointerType("IntPtr")));
            Assert.That(() => _plugin!.WatchArray<UIntPtr>(2, 0), Throws.InvalidOperationException.With.Message.Contains("Memory.ReadPointer"));
        }
    }

    private (IntPtr Root, IntPtr Block) AllocatePath(int value)
    {
        var block = _blocks.AllocateZeroed(16);
        Marshal.WriteInt32(block, 8, value);

        return (_blocks.AllocatePointer(block), block);
    }
}
