using AslHelp.Engines;
using LiveSplit.ComponentUtil;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using ITickCounter = AslHelp.Memory.Watching.ITickCounter;
using Watcher = AslHelp.Memory.Watching.Watcher;

namespace AslHelp.Plugins.Tests.Watching;

// Watch blocks of the test process and fake sources, which the plugin reads like a game.
public sealed class PluginWatcherTests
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

    // A LiveSplit list takes a plugin watcher next to its own watcher, so UpdateAll fills both and the name finds each.
    [Test]
    public void Update_InALiveSplitListWithAPlainWatcher_UpdatesBoth()
    {
        var block = _blocks.Allocate(BitConverter.GetBytes(5));
        var hp = _plugin!.Watch<int>(block);
        hp.Name = "hp";
        MemoryWatcherList watchers = [hp, new MemoryWatcher<int>(block) { Name = "lives" }];

        watchers.UpdateAll(_game!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(((MemoryWatcher<int>)watchers["hp"]).Current, Is.EqualTo(5));
            Assert.That(((MemoryWatcher<int>)watchers["lives"]).Current, Is.EqualTo(5));
        }
    }

    // Watch<int> gives a LiveSplit MemoryWatcher<int>, so a cast gives the typed values.
    [Test]
    public void Update_CastToMemoryWatcherOfInt_GivesTypedCurrentAndOld()
    {
        var block = _blocks.Allocate(BitConverter.GetBytes(5));
        MemoryWatcher<int> watcher = _plugin!.Watch<int>(block);

        _ = watcher.Update(_game!);
        Marshal.WriteInt32(block, 6);
        bool changed = watcher.Update(_game!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(changed, Is.True);
            Assert.That(watcher.Current, Is.EqualTo(6));
            Assert.That(watcher.Old, Is.EqualTo(5));
            Assert.That(watcher.Changed, Is.True);
        }
    }

    // The event of MemoryWatcher<int> fires for a change only, not for the 1st read or an update with the same value.
    [Test]
    public void Update_AValueThatChangesOnce_RaisesOnChangedOnce()
    {
        var block = _blocks.Allocate(BitConverter.GetBytes(5));
        MemoryWatcher<int> watcher = _plugin!.Watch<int>(block);
        List<(int Old, int Current)> changes = [];
        watcher.OnChanged += (old, current) => changes.Add((old, current));

        _ = watcher.Update(_game!);
        Marshal.WriteInt32(block, 6);
        _ = watcher.Update(_game!);
        _ = watcher.Update(_game!);

        Assert.That(changes, Is.EqualTo([(5, 6)]));
    }

    // The event of StringWatcher fires for the new text and an update with the same text keeps the string object.
    [Test]
    public void Update_AStringThatChanges_RaisesOnChangedOfStringWatcher()
    {
        var block = _blocks.Allocate([.. Encoding.UTF8.GetBytes("hp"), 0]);
        StringWatcher watcher = _plugin!.WatchString(3, ReadStringType.UTF8, block);
        List<(string Old, string Current)> changes = [];
        watcher.OnChanged += (old, current) => changes.Add((old, current));

        _ = watcher.Update(_game!);
        string first = watcher.Current;
        _ = watcher.Update(_game!);
        string same = watcher.Current;
        Marshal.Copy(Encoding.UTF8.GetBytes("mp"), 0, block, 2);
        _ = watcher.Update(_game!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(same, Is.SameAs(first));
            Assert.That(changes, Is.EqualTo([("hp", "mp")]));
        }
    }

    // LiveSplit gives default(T) and null before the 1st read, so the plugin watchers do too.
    [Test]
    public void Current_BeforeTheFirstUpdate_IsDefault()
    {
        var block = _blocks.Allocate(BitConverter.GetBytes(5));
        MemoryWatcher<int> number = _plugin!.Watch<int>(block);
        StringWatcher text = _plugin.WatchString(4, ReadStringType.UTF8, block);
        var array = _plugin.WatchArray<int>(1, block);
        var value = _plugin.Watch(new FakeWatcherSource<int>(5));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(number.Current, Is.Zero);
            Assert.That(text.Current, Is.Null);
            Assert.That(array.Current, Is.Null);
            Assert.That(array.Old, Is.Null);
            Assert.That(value.Current, Is.Null);
            Assert.That(value.Changed, Is.False);
        }
    }

    // The 1st good read only fills the values, like in LiveSplit.
    [Test]
    public void Update_TheFirstGoodRead_IsNotAChange()
    {
        var watcher = _plugin!.Watch(new FakeWatcherSource<int>(5));

        bool changed = watcher.Update(_game!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(changed, Is.False);
            Assert.That(watcher.Changed, Is.False);
            Assert.That(watcher.Current, Is.EqualTo(5));
        }
    }

    // DontUpdate keeps both values on a failed read, so the same value after it isn't a change.
    [Test]
    public void Update_AFailedReadWithDontUpdate_KeepsBothValues()
    {
        FakeWatcherSource<int> source = new(1);
        var watcher = _plugin!.Watch(source);
        watcher.FailAction = MemoryWatcher.ReadFailAction.DontUpdate;
        _ = watcher.Update(_game!);
        source.Created[0].Value = 2;
        _ = watcher.Update(_game!);

        source.Created[0].ReadError = new FakeError("The pointer is 0.");
        bool failed = watcher.Update(_game!);
        var afterFail = (watcher.Current, watcher.Old, watcher.Changed);
        source.Created[0].ReadError = null;
        bool recovered = watcher.Update(_game!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(failed, Is.False);
            Assert.That(afterFail, Is.EqualTo((2, 1, false)));
            Assert.That(recovered, Is.False);
            Assert.That(watcher.Current, Is.EqualTo(2));
        }
    }

    // A watcher starts with SetZeroOrNull, which moves the last value to Old and sets null. The next failed read doesn't change it
    // again and a good read does.
    [Test]
    public void Update_AFailedReadWithSetZeroOrNull_ClearsCurrentAndKeepsOld()
    {
        FakeWatcherSource<int> source = new(5);
        var watcher = _plugin!.Watch(source);
        _ = watcher.Update(_game!);

        source.Created[0].ReadError = new FakeError("The pointer is 0.");
        bool cleared = watcher.Update(_game!);
        var afterClear = (watcher.Current, watcher.Old);
        bool clearedAgain = watcher.Update(_game!);
        source.Created[0].ReadError = null;
        bool recovered = watcher.Update(_game!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(watcher.FailAction, Is.EqualTo(MemoryWatcher.ReadFailAction.SetZeroOrNull));
            Assert.That(cleared, Is.True);
            Assert.That(afterClear, Is.EqualTo((null as object, 5 as object)));
            Assert.That(clearedAgain, Is.False);
            Assert.That(recovered, Is.True);
            Assert.That(watcher.Current, Is.EqualTo(5));
        }
    }

    // A typed watcher clears to 0, like MemoryWatcher<int> of LiveSplit.
    [Test]
    public void Update_AFailedTypedReadWithSetZeroOrNull_SetsZero()
    {
        var root = _blocks.AllocatePointer(_blocks.Allocate(BitConverter.GetBytes(5)));
        var watcher = _plugin!.Watch<int>(root, 0);
        _ = watcher.Update(_game!);

        Marshal.WriteIntPtr(root, IntPtr.Zero);
        bool cleared = watcher.Update(_game!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(cleared, Is.True);
            Assert.That(watcher.Current, Is.Zero);
            Assert.That(watcher.Old, Is.EqualTo(5));
        }
    }

    // An interval of 1 hour skips the 2nd update, so the watcher reads once.
    [Test]
    public void Update_InsideTheInterval_DoesntRead()
    {
        FakeWatcherSource<int> source = new(1);
        var watcher = _plugin!.Watch(source);
        watcher.UpdateInterval = TimeSpan.FromHours(1);

        _ = watcher.Update(_game!);
        bool second = watcher.Update(_game!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(second, Is.False);
            Assert.That(source.Created[0].Reads, Is.EqualTo(1));
        }
    }

    // A disabled watcher doesn't read and keeps the value of the last read.
    [Test]
    public void Update_ADisabledWatcher_DoesntReadAndKeepsItsValues()
    {
        FakeWatcherSource<int> source = new(1);
        var watcher = _plugin!.Watch(source);
        _ = watcher.Update(_game!);

        watcher.Enabled = false;
        source.Created[0].Value = 2;
        bool changed = watcher.Update(_game!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(changed, Is.False);
            Assert.That(watcher.Changed, Is.False);
            Assert.That(watcher.Current, Is.EqualTo(1));
            Assert.That(source.Created[0].Reads, Is.EqualTo(1));
        }
    }

    // Reset clears both values like LiveSplit does. The next read fills Current again without a change.
    [Test]
    public void Reset_AfterAValue_ClearsBothAndTheNextReadIsNotAChange()
    {
        FakeWatcherSource<int> source = new(1);
        var watcher = _plugin!.Watch(source);
        _ = watcher.Update(_game!);
        source.Created[0].Value = 2;
        _ = watcher.Update(_game!);

        watcher.Reset();
        var afterReset = (watcher.Current, watcher.Old);
        bool changed = watcher.Update(_game!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(afterReset, Is.EqualTo((null as object, null as object)));
            Assert.That(changed, Is.False);
            Assert.That(watcher.Current, Is.EqualTo(2));
        }
    }

    // A list of the script updates without PluginBase.Update(), so each update is 1 fresh read.
    [Test]
    public void Update_TwiceOutsidePluginUpdate_ReadsTwice()
    {
        FakeWatcherSource<int> source = new(1);
        var watcher = _plugin!.Watch(source);

        _ = watcher.Update(_game!);
        _ = watcher.Update(_game!);

        Assert.That(source.Created[0].Reads, Is.EqualTo(2));
    }

    // PluginBase.Update() updates every watcher of PluginBase.Watchers with 1 read each.
    [Test]
    public void PluginUpdate_AWatcherOfPluginWatchers_ReadsOnce()
    {
        FakeWatcherSource<int> source = new(1);
        _plugin!.Watchers["hp"] = source;

        _plugin.Update();

        Assert.That(source.Created[0].Reads, Is.EqualTo(1));
    }

    // An update after PluginBase.Update() in the same cycle doesn't read again, so Changed keeps the value of the round.
    [Test]
    public void Update_AfterPluginUpdateInTheSameCycle_DoesntReadAgainAndKeepsChanged()
    {
        FakeWatcherSource<int> source = new(1);
        _plugin!.Watchers["hp"] = source;
        var watcher = (MemoryWatcher)_plugin.Watchers["hp"];
        _plugin.Update();

        source.Created[0].Value = 2;
        _plugin.Update();
        _ = watcher.Update(_game!);
        var afterUpdateAll = (source.Created[0].Reads, watcher.Changed);
        _plugin.Update();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(afterUpdateAll, Is.EqualTo((2, true)));
            Assert.That(source.Created[0].Reads, Is.EqualTo(3));
        }
    }

    // The watchers of PluginBase.Watchers read on 1 tick per round. A watcher of a script list gets a tick of its own on each update.
    [Test]
    public void PluginUpdate_TwoSourcesWithTheSameTick_ShareTheTick()
    {
        TickSource source = new();
        _plugin!.Watchers["a"] = source;
        _plugin.Watchers["b"] = source;
        var first = _plugin.Watch(source);
        var second = _plugin.Watch(source);

        _plugin.Update();
        _ = first.Update(_game!);
        _ = second.Update(_game!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(source.Ticks[0], Is.EqualTo(source.Ticks[1]));
            Assert.That(source.Ticks[2], Is.Not.EqualTo(source.Ticks[1]));
            Assert.That(source.Ticks[3], Is.Not.EqualTo(source.Ticks[2]));
        }
    }

    // A source that throws stops the update with its own exception.
    [Test]
    public void Update_AnInnerReadThatThrows_ThrowsItsException()
    {
        var watcher = _plugin!.Watch(new ThrowingSource());

        Assert.That(() => watcher.Update(_game!), Throws.InvalidOperationException.With.Message.EqualTo("The pipe is closed."));
    }

    // A read with equal values isn't a change and Current keeps its array. 1 new element is a change with a new array, which Current of
    // the base type returns too.
    [Test]
    public void Update_AnArrayWithEqualContents_KeepsTheSameArrayAndIsNotAChange()
    {
        var block = _blocks.AllocateZeroed(16);
        var watcher = _plugin!.WatchArray<int>(4, block);
        _ = watcher.Update(_game!);
        int[]? first = watcher.Current;

        bool unchanged = watcher.Update(_game!);
        int[]? same = watcher.Current;
        Marshal.WriteInt32(block, 12, 5);
        bool changed = watcher.Update(_game!);
        MemoryWatcher untyped = watcher;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first, Is.EqualTo([0, 0, 0, 0]));
            Assert.That(unchanged, Is.False);
            Assert.That(same, Is.SameAs(first));
            Assert.That(changed, Is.True);
            Assert.That(watcher.Current, Is.EqualTo([0, 0, 0, 5]));
            Assert.That(watcher.Old, Is.SameAs(first));
            Assert.That(untyped.Current, Is.SameAs(watcher.Current));
        }
    }

    // A failed read moves the last array to Old and sets null instead of an array of zeros. The 2nd failed read isn't a change.
    [Test]
    public void Update_AFailedArrayReadWithSetZeroOrNull_ClearsCurrentAndKeepsOld()
    {
        var block = _blocks.Allocate(BitConverter.GetBytes(5));
        var root = _blocks.AllocatePointer(block);
        var watcher = _plugin!.WatchArray<int>(1, root, 0);
        _ = watcher.Update(_game!);

        Marshal.WriteIntPtr(root, IntPtr.Zero);
        bool cleared = watcher.Update(_game!);
        var (current, old) = (watcher.Current, watcher.Old);
        bool clearedAgain = watcher.Update(_game!);
        Marshal.WriteIntPtr(root, block);
        bool recovered = watcher.Update(_game!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(watcher.FailAction, Is.EqualTo(MemoryWatcher.ReadFailAction.SetZeroOrNull));
            Assert.That((cleared, clearedAgain, recovered), Is.EqualTo((true, false, true)));
            Assert.That(current, Is.Null);
            Assert.That(old, Is.EqualTo([5]));
            Assert.That(watcher.Current, Is.EqualTo([5]));
        }
    }

    // DontUpdate keeps both arrays on a failed read, so equal values after it aren't a change.
    [Test]
    public void Update_AFailedArrayReadWithDontUpdate_KeepsBothArrays()
    {
        var block = _blocks.Allocate(BitConverter.GetBytes(5));
        var root = _blocks.AllocatePointer(block);
        var watcher = _plugin!.WatchArray<int>(1, root, 0);
        watcher.FailAction = MemoryWatcher.ReadFailAction.DontUpdate;
        _ = watcher.Update(_game!);
        Marshal.WriteInt32(block, 6);
        _ = watcher.Update(_game!);

        Marshal.WriteIntPtr(root, IntPtr.Zero);
        bool failed = watcher.Update(_game!);
        var (current, old) = (watcher.Current, watcher.Old);
        Marshal.WriteIntPtr(root, block);
        bool recovered = watcher.Update(_game!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((failed, recovered), Is.EqualTo((false, false)));
            Assert.That(current, Is.EqualTo([6]));
            Assert.That(old, Is.EqualTo([5]));
            Assert.That(watcher.Current, Is.EqualTo([6]));
        }
    }

    // Reset clears both arrays to null, so the next read fills Current again without a change.
    [Test]
    public void Reset_AnArrayWatcher_ClearsBothAndTheNextReadIsNotAChange()
    {
        var block = _blocks.Allocate(BitConverter.GetBytes(5));
        var watcher = _plugin!.WatchArray<int>(1, block);
        _ = watcher.Update(_game!);
        Marshal.WriteInt32(block, 6);
        _ = watcher.Update(_game!);

        watcher.Reset();
        var (current, old) = (watcher.Current, watcher.Old);
        bool changed = watcher.Update(_game!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(current, Is.Null);
            Assert.That(old, Is.Null);
            Assert.That(changed, Is.False);
            Assert.That(watcher.Current, Is.EqualTo([6]));
        }
    }

    // 0 and -0 are equal floats with other bits, so both locations compare them like ArrayWatcher of AslHelp.Memory.
    [Test]
    public void Update_AFloatArrayFrom0ToMinus0_IsNotAChangeAtBothLocations()
    {
        var block = _blocks.AllocateZeroed(8);
        var pointerWatcher = _plugin!.WatchArray<float>(2, _blocks.AllocatePointer(block), 0);
        var addressWatcher = _plugin.WatchArray<float>(2, block);
        _ = pointerWatcher.Update(_game!);
        _ = addressWatcher.Update(_game!);

        Marshal.WriteInt32(block, 4, unchecked((int)0x80000000));

        Assert.That((pointerWatcher.Update(_game!), addressWatcher.Update(_game!)), Is.EqualTo((false, false)));
    }
}

file sealed class ThrowingSource : IWatcherSource
{
    public Watcher CreateWatcher(ITickCounter ticks)
    {
        return new ThrowingWatcher(ticks);
    }
}

file sealed class ThrowingWatcher(ITickCounter ticks) : Memory.Watching.Watcher<int>(ticks)
{
    protected override Result<int> Read()
    {
        throw new InvalidOperationException("The pipe is closed.");
    }
}

// Keep the tick of each read, in the order of the reads.
file sealed class TickSource : IWatcherSource
{
    public List<long> Ticks { get; } = [];

    public Watcher CreateWatcher(ITickCounter ticks)
    {
        return new TickWatcher(ticks, Ticks);
    }
}

file sealed class TickWatcher(ITickCounter ticks, List<long> readTicks) : Memory.Watching.Watcher<long>(ticks)
{
    protected override Result<long> Read()
    {
        readTicks.Add(Ticks.Value);

        return Ticks.Value;
    }
}
