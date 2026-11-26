using LiveSplit.ComponentUtil;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace AslHelp.Plugins.Tests.Watching;

public sealed class PluginWatcherEdgeTests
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

    // Watchers["hp"].Current of a Watch<int> is 0 until a read works, so current.hp is 0 too and not null.
    [Test]
    public void MapTo_ATypedWatcherWhosePointerIsNullYet_WritesZero()
    {
        var root = _blocks.AllocatePointer(IntPtr.Zero);
        _plugin!.Watchers["hp"] = _plugin.Watch<int>(new DeepPointer(root, 0));
        Dictionary<string, object?> current = [];

        _plugin.Update();
        _plugin.Watchers.MapTo(current);

        Assert.That(current["hp"], Is.Zero);
    }

    // OnWatcherDataChanged of a script list fires once per plugin watcher that changed and not for the ones that stayed.
    [Test]
    public void UpdateAll_AScriptListWithAnEvent_RaisesItForTheChangedWatchersOnly()
    {
        var number = _blocks.Allocate(BitConverter.GetBytes(5));
        var text = _blocks.Allocate([.. Encoding.UTF8.GetBytes("hp"), 0]);
        FakeWatcherSource<int> source = new(1);
        MemoryWatcherList watchers =
        [
            _plugin!.Watch<int>(number),
            _plugin.WatchString(text, ReadStringType.UTF8, 3),
            _plugin.Watch(source),
        ];
        watchers[0].Name = "hp";
        watchers[1].Name = "name";
        watchers[2].Name = "chain";
        List<string> changed = [];
        watchers.OnWatcherDataChanged += watcher => changed.Add(watcher.Name);
        watchers.UpdateAll(_game!);

        Marshal.WriteInt32(number, 6);
        source.Created[0].Value = 2;
        watchers.UpdateAll(_game!);
        watchers.UpdateAll(_game!);

        Assert.That(changed, Is.EqualTo(["hp", "chain"]));
    }

    // SetZeroOrNull on a typed watcher goes to 0 and back, like a MemoryWatcher<int> of LiveSplit, also when the value comes back the same.
    [Test]
    public void Update_ATypedReadThatFailsAndComesBackWithSetZeroOrNull_RaisesOnChangedBothWays()
    {
        var block = _blocks.Allocate(BitConverter.GetBytes(5));
        var root = _blocks.AllocatePointer(block);
        MemoryWatcher<int> watcher = _plugin!.Watch<int>(new DeepPointer(root, 0));
        watcher.FailAction = MemoryWatcher.ReadFailAction.SetZeroOrNull;
        List<(int Old, int Current)> changes = [];
        watcher.OnChanged += (old, current) => changes.Add((old, current));
        _ = watcher.Update(_game!);

        Marshal.WriteIntPtr(root, IntPtr.Zero);
        _ = watcher.Update(_game!);
        Marshal.WriteIntPtr(root, block);
        _ = watcher.Update(_game!);
        _ = watcher.Update(_game!);

        Assert.That(changes, Is.EqualTo([(5, 0), (0, 5)]));
    }

    // DontUpdate keeps the last good value through the failed reads, so the 1st read after them compares with that value.
    [Test]
    public void Update_AValueThatChangedWhileReadsFailedWithDontUpdate_IsAChangeFromTheLastGoodValue()
    {
        var block = _blocks.Allocate(BitConverter.GetBytes(5));
        var root = _blocks.AllocatePointer(block);
        MemoryWatcher<int> watcher = _plugin!.Watch<int>(new DeepPointer(root, 0));
        _ = watcher.Update(_game!);

        Marshal.WriteIntPtr(root, IntPtr.Zero);
        bool failed = watcher.Update(_game!);
        Marshal.WriteInt32(block, 7);
        Marshal.WriteIntPtr(root, block);
        bool back = watcher.Update(_game!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((failed, back), Is.EqualTo((false, true)));
            Assert.That((watcher.Old, watcher.Current), Is.EqualTo((5, 7)));
        }
    }

    // The array of a DeepPointer compares its contents, so a change in the last of 1,000,000 values counts and an equal read keeps the array.
    [Test]
    public void WatchArray_AMillionValuesThroughADeepPointer_FindsAChangeInTheLastOne()
    {
        const int Length = 1_000_000;

        var block = _blocks.AllocateZeroed(Length * sizeof(int));
        var watcher = _plugin!.WatchArray<int>(new DeepPointer(block), Length);
        _ = watcher.Update(_game!);

        Marshal.WriteInt32(block, (Length - 1) * sizeof(int), 7);
        bool changed = watcher.Update(_game!);
        object? afterChange = watcher.Current;
        bool again = watcher.Update(_game!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((changed, again), Is.EqualTo((true, false)));
            Assert.That(((int[])afterChange!)[Length - 1], Is.EqualTo(7));
            Assert.That(watcher.Current, Is.SameAs(afterChange));
        }
    }

    // An array of 0 values reads as an empty array and never changes, through a DeepPointer and an address alike.
    [Test]
    public void WatchArray_ALengthOfZero_GivesAnEmptyArrayThatNeverChanges()
    {
        var block = _blocks.Allocate(BitConverter.GetBytes(5));
        var byPointer = _plugin!.WatchArray<int>(new DeepPointer(block), 0);
        var byAddress = _plugin.WatchArray<int>(block, 0);

        bool[] changes = [.. Enumerable.Range(0, 3).SelectMany(_ => new[] { byPointer.Update(_game!), byAddress.Update(_game!) })];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(changes, Has.All.False);
            Assert.That(byPointer.Current, Is.EqualTo(Array.Empty<int>()));
            Assert.That(byAddress.Current, Is.EqualTo(Array.Empty<int>()));
        }
    }

    // A negative length fails at the call for an address too, like for a DeepPointer.
    [Test]
    public void WatchArrayAndWatchString_AnAddressWithANegativeLength_ThrowArgumentOutOfRange()
    {
        var block = _blocks.Allocate(BitConverter.GetBytes(5));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => _plugin!.WatchArray<int>(block, -1), Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(() => _plugin!.WatchString(block, ReadStringType.UTF8, -1), Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(() => _plugin!.WatchArray<int>(new DeepPointer(block), -1), Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(
                () => _plugin!.WatchString(new DeepPointer(block), ReadStringType.UTF16, -1),
                Throws.TypeOf<ArgumentOutOfRangeException>());
        }
    }

    // A UTF-16 string with a surrogate pair reads whole and a change of only the 2nd half of the pair is a change.
    [Test]
    public void WatchString_AnEmojiThatChangesInItsLowSurrogate_RaisesOnChangedOnce()
    {
        var block = _blocks.Allocate([.. Encoding.Unicode.GetBytes("a\U0001F600"), 0, 0]);
        StringWatcher watcher = _plugin!.WatchString(block, ReadStringType.UTF16, 4);
        List<(string Old, string Current)> changes = [];
        watcher.OnChanged += (old, current) => changes.Add((old, current));
        _ = watcher.Update(_game!);

        byte[] next = Encoding.Unicode.GetBytes("a\U0001F601");
        Marshal.Copy(next, 0, block, next.Length);
        _ = watcher.Update(_game!);
        _ = watcher.Update(_game!);

        Assert.That(changes, Is.EqualTo([("a\U0001F600", "a\U0001F601")]));
    }

    // The registry compares keys ordinally, so "hp" and "HP" are 2 watchers and MapTo writes both.
    [Test]
    public void MapTo_2NamesThatDifferByCase_WritesBoth()
    {
        _plugin!.Watchers["hp"] = new FakeWatcherSource<int>(1);
        _plugin.Watchers["HP"] = new FakeWatcherSource<int>(2);
        Dictionary<string, object?> current = [];

        _plugin.Update();
        _plugin.Watchers.MapTo(current);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_plugin.Watchers, Has.Count.EqualTo(2));
            Assert.That((current["hp"], current["HP"]), Is.EqualTo((1, 2)));
        }
    }
}
