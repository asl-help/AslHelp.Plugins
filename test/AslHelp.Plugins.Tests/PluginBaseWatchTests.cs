using AslHelp.Plugins.Watching;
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
    public void Watch_APathFromAnAddress_ReadsThroughThePointer()
    {
        var (root, _) = AllocatePath(1234);

        Assert.That(UpdatedCurrent(_plugin!.Watch<int>(root, 8)), Is.EqualTo(1234));
    }

    // A path with only a number starts in the main module, so offset 0 reads the MZ of the executable.
    [Test]
    public void Watch_APathInTheMainModule_ReadsFromTheMainModule()
    {
        Assert.That(UpdatedCurrent(_plugin!.Watch<ushort>(0)), Is.EqualTo(0x5A4D));
    }

    // The module name matches ignoring case and offset 0 reads the MZ of that module, by name and as a module.
    [Test]
    public void Watch_APathInAModule_ReadsFromThatModule()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(UpdatedCurrent(_plugin!.Watch<ushort>("KERNEL32.DLL", 0)), Is.EqualTo(0x5A4D));
            Assert.That(UpdatedCurrent(_plugin.Watch<ushort>(_plugin.Memory.Modules["kernel32.dll"], 0)), Is.EqualTo(0x5A4D));
        }
    }

    // The module of a watcher is found once, so a module that isn't loaded fails in the line that creates the watcher.
    [Test]
    public void Watch_InAModuleThatIsntLoaded_ThrowsWithTheName()
    {
        Assert.That(
            () => _plugin!.Watch<int>("missing.dll", 0),
            Throws.InvalidOperationException.With.Message.EqualTo(SR.FormatModuleNotFound("missing.dll")));
    }

    // An address reads the value there, without a pointer on the way.
    [Test]
    public void Watch_AnAddress_ReadsTheValueThere()
    {
        var (_, block) = AllocatePath(1234);

        Assert.That(UpdatedCurrent(_plugin!.Watch<int>(block + 8)), Is.EqualTo(1234));
    }

    // A null pointer on the way sets the value to 0, because the watcher starts with SetZeroOrNull. The plugin logs the reason once.
    [Test]
    public void Watch_APathWithANullPointer_LogsTheReasonOnce()
    {
        var (root, _) = AllocatePath(1234);
        var watcher = _plugin!.Watch<int>(root, 8);
        _plugin.Watchers["hp"] = watcher;
        _plugin.Update();

        Marshal.WriteIntPtr(root, IntPtr.Zero);
        _plugin.Update();
        _plugin.Update();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(watcher.Current, Is.Zero);
            Assert.That(
                _trace!.Lines.Where(static line => line.Line.Contains("watcher hp: ")).Select(static line => line.Line),
                Has.One.Contains("watcher hp: ").And.Contains("0x8"));
        }
    }

    // The watcher reads on each update, so a write only shows after Update.
    [Test]
    public void Watch_AValueThatChanges_SetsChangedAndOld()
    {
        var (root, block) = AllocatePath(1);
        var watcher = _plugin!.Watch<int>(root, 8);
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

        _plugin!.Watchers["hp"] = _plugin.Watch<int>(root, 8);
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
            Assert.That(UpdatedCurrent(_plugin!.WatchString(5, ReadStringType.UTF8, block)), Is.EqualTo("hé"));
            Assert.That(UpdatedCurrent(_plugin.WatchString(5, ReadStringType.UTF8, _blocks.AllocatePointer(block), 0)), Is.EqualTo("hé"));
        }
    }

    // UTF16 reads chars and gives the new text after an update. UTF8 stops at the 0 byte after the 1st char.
    [Test]
    public void WatchString_WithUtf16_GivesTheStringAndChanged()
    {
        var block = _blocks.Allocate([.. Encoding.Unicode.GetBytes("hp"), 0, 0]);
        var watcher = _plugin!.WatchString(3, ReadStringType.UTF16, block);
        _ = watcher.Update(_game!);
        string before = watcher.Current;

        Marshal.Copy(Encoding.Unicode.GetBytes("mp"), 0, block, 4);
        _ = watcher.Update(_game!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(before, Is.EqualTo("hp"));
            Assert.That(watcher.Current, Is.EqualTo("mp"));
            Assert.That(watcher.Changed, Is.True);
            Assert.That(UpdatedCurrent(_plugin.WatchString(6, ReadStringType.UTF8, block)), Is.EqualTo("m"));
        }
    }

    // The watchers map the type like the reads, so a cast number fails when the watcher is created.
    [Test]
    public void WatchString_WithAnUndefinedType_ThrowsArgumentOutOfRange()
    {
        var block = _blocks.Allocate([1, 2, 3, 4]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => _plugin!.WatchString(4, (ReadStringType)7, block), Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(() => _plugin!.WatchString(4, (ReadStringType)7, 0), Throws.TypeOf<ArgumentOutOfRangeException>());
        }
    }

    // The array compares its contents, so 1 changed element counts as a change. Current and Old are arrays without a cast.
    [Test]
    public void WatchArray_OneElementChanges_SetsChangedAndOld()
    {
        var block = _blocks.AllocateZeroed(16);
        var watcher = _plugin!.WatchArray<int>(4, block);
        _ = watcher.Update(_game!);

        Marshal.WriteInt32(block, 12, 5);
        _ = watcher.Update(_game!);
        int[]? current = watcher.Current;
        int[]? old = watcher.Old;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(watcher.Changed, Is.True);
            Assert.That(current, Is.EqualTo([0, 0, 0, 5]));
            Assert.That(old, Is.EqualTo([0, 0, 0, 0]));
        }
    }

    // Each location form returns the typed watcher. The 3 module forms read the MZ of the module.
    [Test]
    public void WatchArray_EveryLocationForm_ReturnsTheTypedWatcher()
    {
        byte[] mz = [0x4D, 0x5A];
        var block = _blocks.Allocate(mz);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(UpdatedArray(_plugin!.WatchArray<byte>(2, 0)), Is.EqualTo(mz));
            Assert.That(UpdatedArray(_plugin.WatchArray<byte>(2, "kernel32.dll", 0)), Is.EqualTo(mz));
            Assert.That(UpdatedArray(_plugin.WatchArray<byte>(2, _plugin.Memory.MainModule, 0)), Is.EqualTo(mz));
            Assert.That(UpdatedArray(_plugin.WatchArray<byte>(2, block)), Is.EqualTo(mz));
        }
    }

    // Each watch form follows its offsets from the pointer at the start, also an array of 0 elements.
    [Test]
    public void WatchForms_APointerPath_ReadAtTheEndOfThePath()
    {
        var values = _blocks.Allocate([0, 0, 0, 0, 7, 0, 0, 0, 9, 0, 0, 0, 0x68, 0x70, 0]);
        var root = _blocks.AllocatePointer(values);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(UpdatedCurrent(_plugin!.Watch<int>(root, 4)), Is.EqualTo(7));
            Assert.That((int[]?)UpdatedCurrent(_plugin.WatchArray<int>(2, root, 4)), Is.EqualTo([7, 9]));
            Assert.That(UpdatedCurrent(_plugin.WatchArray<int>(0, root, 4)), Is.Empty);
            Assert.That(UpdatedCurrent(_plugin.WatchString(3, ReadStringType.ASCII, root, 12)), Is.EqualTo("hp"));
        }
    }

    // Each watch form throws for null offsets before it builds the path of its watcher.
    [Test]
    public void WatchForms_NullOffsets_ThrowArgumentNull()
    {
        var block = _blocks.AllocateZeroed(8);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => _plugin!.Watch<int>(block, null!), Throws.ArgumentNullException);
            Assert.That(() => _plugin!.WatchArray<int>(2, block, null!), Throws.ArgumentNullException);
            Assert.That(() => _plugin!.WatchString(4, ReadStringType.ASCII, block, null!), Throws.ArgumentNullException);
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
            Assert.That(() => _plugin!.Watch<int>(0), Throws.InvalidOperationException.With.Message.EqualTo(SR.GameNotConnected));
        }
    }

    // AslHelp.Memory can't read a type of the host size, so the watcher would stay at 0 without the throw.
    [Test]
    public void Watch_APointerType_ThrowsWithReadPointer()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                () => _plugin!.Watch<IntPtr>(0),
                Throws.InvalidOperationException.With.Message.EqualTo(SR.FormatPointerTypeUnsupported("IntPtr")));
            Assert.That(
                () => _plugin!.WatchArray<UIntPtr>(2, IntPtr.Zero),
                Throws.InvalidOperationException.With.Message.Contains("Memory.ReadPointer"));
        }
    }

    private byte[]? UpdatedArray(PluginArrayWatcher<byte> watcher)
    {
        _ = watcher.Update(_game!);

        return watcher.Current;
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
