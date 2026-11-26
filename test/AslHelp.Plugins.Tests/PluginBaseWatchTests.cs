using LiveSplit.ComponentUtil;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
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
    private TraceRecorder? _trace;

    [SetUp]
    public void SetUp()
    {
        _blocks = new();
        _game = Process.GetCurrentProcess();
        _host = new() { Game = _game };
        _plugin = new(_host);
        _plugin.Initialize();
        _trace = new();
    }

    [TearDown]
    public void TearDown()
    {
        _plugin?.Shutdown();
        _trace?.Dispose();
        _game?.Dispose();
        _blocks.Dispose();
    }

    // The root block points at the value block and the value is 8 bytes into it, like the offsets of LiveSplit.
    [Test]
    public void Watch_ADeepPointerWithOffsets_ReadsThroughThePointer()
    {
        var (root, _) = AllocatePath(1234);

        Assert.That(UpdatedCurrent(_plugin!.Watch<int>(new DeepPointer(root, 8))), Is.EqualTo(1234));
    }

    // A DeepPointer with only a number starts in the main module, so offset 0 reads the MZ of the executable.
    [Test]
    public void Watch_ADeepPointerInTheMainModule_ReadsFromTheMainModule()
    {
        Assert.That(UpdatedCurrent(_plugin!.Watch<ushort>(new DeepPointer(0))), Is.EqualTo(0x5A4D));
    }

    // LiveSplit matches the module name ignoring case and offset 0 reads the MZ of that module.
    [Test]
    public void Watch_ADeepPointerInAModule_ReadsFromThatModule()
    {
        Assert.That(UpdatedCurrent(_plugin!.Watch<ushort>(new DeepPointer("KERNEL32.DLL", 0))), Is.EqualTo(0x5A4D));
    }

    // An address reads the value there, without a pointer on the way.
    [Test]
    public void Watch_AnAddress_ReadsTheValueThere()
    {
        var (_, block) = AllocatePath(1234);

        Assert.That(UpdatedCurrent(_plugin!.Watch<int>(block + 8)), Is.EqualTo(1234));
    }

    // A null pointer on the way keeps the last value like DontUpdate in LiveSplit. The plugin logs the reason once.
    [Test]
    public void Watch_ADeepPointerWithANullPointer_LogsThePointerReasonOnce()
    {
        var (root, _) = AllocatePath(1234);
        var watcher = _plugin!.Watch<int>(new DeepPointer(root, 8));
        _plugin.Watchers["hp"] = watcher;
        _plugin.Update();

        Marshal.WriteIntPtr(root, IntPtr.Zero);
        _plugin.Update();
        _plugin.Update();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(watcher.Current, Is.EqualTo(1234));
            Assert.That(
                _trace!.Lines.Where(static line => line.Line.Contains("watcher hp: ")).Select(static line => line.Line),
                Has.One.EndsWith("watcher hp: " + SR.PointerUnresolved));
        }
    }

    // The watcher reads on each update, so a write only shows after Update.
    [Test]
    public void Watch_AValueThatChanges_SetsChangedAndOld()
    {
        var (root, block) = AllocatePath(1);
        var watcher = _plugin!.Watch<int>(new DeepPointer(root, 8));
        _ = watcher.Update(_game!);

        Marshal.WriteInt32(block, 8, 2);
        int beforeUpdate = watcher.Current;
        _ = watcher.Update(_game!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(beforeUpdate, Is.EqualTo(1));
            Assert.That(watcher.Current, Is.EqualTo(2));
            Assert.That(watcher.Old, Is.EqualTo(1));
            Assert.That(watcher.Changed, Is.True);
        }
    }

    // Watchers["hp"] = Watch<int>(...) takes the LiveSplit watcher, so Update and MapTo write current["hp"].
    [Test]
    public void Watch_RegisteredByName_MapsIntoCurrent()
    {
        var (root, _) = AllocatePath(1234);
        Dictionary<string, object?> current = [];

        _plugin!.Watchers["hp"] = _plugin.Watch<int>(new DeepPointer(root, 8));
        _plugin.Update();
        _plugin.Watchers.MapTo(current);

        Assert.That(current["hp"], Is.EqualTo(1234));
    }

    // The length counts bytes, é takes 2 of them and the string ends at the 0.
    [Test]
    public void WatchString_WithUtf8_CutsAtTheTerminator()
    {
        var block = _blocks.Allocate([.. Encoding.UTF8.GetBytes("hé"), 0, (byte)'x']);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(UpdatedCurrent(_plugin!.WatchString(block, ReadStringType.UTF8, 5)), Is.EqualTo("hé"));
            Assert.That(UpdatedCurrent(_plugin.WatchString(new DeepPointer(block), ReadStringType.UTF8, 5)), Is.EqualTo("hé"));
        }
    }

    // UTF16 reads chars and gives the new text after an update. UTF8 stops at the 0 byte after the 1st char.
    [Test]
    public void WatchString_WithUtf16_GivesTheStringAndChanged()
    {
        var block = _blocks.Allocate([.. Encoding.Unicode.GetBytes("hp"), 0, 0]);
        var watcher = _plugin!.WatchString(block, ReadStringType.UTF16, 3);
        _ = watcher.Update(_game!);
        string before = watcher.Current;

        Marshal.Copy(Encoding.Unicode.GetBytes("mp"), 0, block, 4);
        _ = watcher.Update(_game!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(before, Is.EqualTo("hp"));
            Assert.That(watcher.Current, Is.EqualTo("mp"));
            Assert.That(watcher.Changed, Is.True);
            Assert.That(UpdatedCurrent(_plugin.WatchString(block, ReadStringType.UTF8, 6)), Is.EqualTo("m"));
        }
    }

    // The watchers map the type like the reads, so a cast number fails when the watcher is created.
    [Test]
    public void WatchString_WithAnUndefinedType_ThrowsArgumentOutOfRange()
    {
        var block = _blocks.Allocate([1, 2, 3, 4]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => _plugin!.WatchString(block, (ReadStringType)7, 4), Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(() => _plugin!.WatchString(new DeepPointer(block), (ReadStringType)7, 4), Throws.TypeOf<ArgumentOutOfRangeException>());
        }
    }

    // The array compares its contents, so 1 changed element counts as a change.
    [Test]
    public void WatchArray_OneElementChanges_SetsChanged()
    {
        var block = _blocks.AllocateZeroed(16);
        var watcher = _plugin!.WatchArray<int>(block, 4);
        _ = watcher.Update(_game!);

        Marshal.WriteInt32(block, 12, 5);
        _ = watcher.Update(_game!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(watcher.Changed, Is.True);
            Assert.That((int[])watcher.Current, Is.EqualTo([0, 0, 0, 5]));
        }
    }

    // Without a game there's nothing to read, so the message points the author at init {}.
    [Test]
    public void Watch_WithoutAGame_ThrowsWithNotConnected()
    {
        _host.Game = null;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => _plugin!.Watch<int>(IntPtr.Zero), Throws.InvalidOperationException.With.Message.EqualTo(SR.GameNotConnected));
            Assert.That(() => _plugin!.Watch<int>(new DeepPointer(0)), Throws.InvalidOperationException.With.Message.EqualTo(SR.GameNotConnected));
        }
    }

    // AslHelp.Memory can't read a type of the host size, so the watcher would stay at 0 without the throw.
    [Test]
    public void Watch_APointerType_ThrowsWithReadPointer()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                () => _plugin!.Watch<IntPtr>(new DeepPointer(0)),
                Throws.InvalidOperationException.With.Message.EqualTo(SR.FormatWatchPointerType("IntPtr")));
            Assert.That(
                () => _plugin!.WatchArray<UIntPtr>(IntPtr.Zero, 2),
                Throws.InvalidOperationException.With.Message.Contains("Memory.ReadPointer"));
        }
    }

    private object? UpdatedCurrent(MemoryWatcher watcher)
    {
        _ = watcher.Update(_game!);

        return watcher.Current;
    }

    private (IntPtr Root, IntPtr Block) AllocatePath(int value)
    {
        var block = _blocks.AllocateZeroed(16);
        Marshal.WriteInt32(block, 8, value);

        return (_blocks.AllocatePointer(block), block);
    }
}
