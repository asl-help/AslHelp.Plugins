using AslHelp.Engines;
using AslHelp.Plugins.Watching;
using LiveSplit.ComponentUtil;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using ITickCounter = AslHelp.Memory.Watching.ITickCounter;
using Watcher = AslHelp.Memory.Watching.Watcher;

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
        _plugin!.Watchers["hp"] = _plugin.Watch<int>(root, 0);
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
            _plugin.WatchString(3, ReadStringType.UTF8, text),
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
        MemoryWatcher<int> watcher = _plugin!.Watch<int>(root, 0);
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
        MemoryWatcher<int> watcher = _plugin!.Watch<int>(root, 0);
        watcher.FailAction = MemoryWatcher.ReadFailAction.DontUpdate;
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

    // The array of a path compares its contents, so a change in the last of 1,000,000 values counts and an equal read keeps the array.
    [Test]
    public void WatchArray_AMillionValuesThroughAPath_FindsAChangeInTheLastOne()
    {
        const int Length = 1_000_000;

        var block = _blocks.AllocateZeroed(Length * sizeof(int));
        var watcher = _plugin!.WatchArray<int>(Length, _blocks.AllocatePointer(block), 0);
        _ = watcher.Update(_game!);

        Marshal.WriteInt32(block, (Length - 1) * sizeof(int), 7);
        bool changed = watcher.Update(_game!);
        int[]? afterChange = watcher.Current;
        bool again = watcher.Update(_game!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((changed, again), Is.EqualTo((true, false)));
            Assert.That(afterChange![Length - 1], Is.EqualTo(7));
            Assert.That(watcher.Current, Is.SameAs(afterChange));
        }
    }

    // An array of 0 values reads as an empty array and never changes, through a path and an address alike.
    [Test]
    public void WatchArray_ALengthOfZero_GivesAnEmptyArrayThatNeverChanges()
    {
        var block = _blocks.Allocate(BitConverter.GetBytes(5));
        var byPointer = _plugin!.WatchArray<int>(0, _blocks.AllocatePointer(block), 0);
        var byAddress = _plugin.WatchArray<int>(0, block);

        bool[] changes = [.. Enumerable.Range(0, 3).SelectMany(_ => new[] { byPointer.Update(_game!), byAddress.Update(_game!) })];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(changes, Has.All.False);
            Assert.That(byPointer.Current, Is.EqualTo(Array.Empty<int>()));
            Assert.That(byAddress.Current, Is.EqualTo(Array.Empty<int>()));
        }
    }

    // A null pointer only fails a read of 0 values when the path reads another pointer through it. The path with 1 offset ends at the
    // null pointer and reads an empty array.
    [Test]
    public void WatchArray_ALengthOfZeroBehindANullPointer_IsNullOnlyWithAPointerAfterIt()
    {
        var root = _blocks.AllocatePointer(IntPtr.Zero);
        var lastPointer = _plugin!.WatchArray<int>(0, root, 0);
        var pointerAfterIt = _plugin.WatchArray<int>(0, root, 0, 0);

        bool[] changes = [.. Enumerable.Range(0, 2).SelectMany(_ => new[] { lastPointer.Update(_game!), pointerAfterIt.Update(_game!) })];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(changes, Has.All.False);
            Assert.That(lastPointer.Current, Is.EqualTo(Array.Empty<int>()));
            Assert.That(pointerAfterIt.Current, Is.Null);
        }
    }

    // An array set through the typed Current or Old is the same object through the base type.
    [Test]
    public void CurrentAndOld_SetOnAnArrayWatcher_AreTheSameThroughTheBase()
    {
        int[] current = [1];
        int[] old = [2];
        var watcher = _plugin!.WatchArray<int>(1, _blocks.AllocateZeroed(sizeof(int)));
        MemoryWatcher untyped = watcher;

        watcher.Current = current;
        watcher.Old = old;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(untyped.Current, Is.SameAs(current));
            Assert.That(untyped.Old, Is.SameAs(old));
        }
    }

    // A script can set any object through the base type, so an update compares the objects without a cast to the array type.
    [Test]
    public void Update_AnArrayWatcherWithAnotherTypeSetThroughTheBase_DoesntThrow()
    {
        var block = _blocks.Allocate(BitConverter.GetBytes(5));
        var watcher = _plugin!.WatchArray<int>(1, block);
        MemoryWatcher untyped = watcher;
        _ = watcher.Update(_game!);

        untyped.Current = "hp";
        bool unchanged = watcher.Update(_game!);
        Marshal.WriteInt32(block, 6);
        bool changed = watcher.Update(_game!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((unchanged, changed), Is.EqualTo((false, true)));
            Assert.That(untyped.Old, Is.EqualTo("hp"));
            Assert.That(watcher.Current, Is.EqualTo([6]));
        }
    }

    // An array watcher and a PluginWatcher over the same memory have the same results through writes, failed reads, both fail actions,
    // resets, disabled updates, rounds of the plugin and values a script sets.
    [Test]
    [SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "The test needs the same steps on each run.")]
    public void Update_AnArrayWatcherAndAPluginWatcherThroughRandomSteps_HaveTheSameValues()
    {
        var block = _blocks.AllocateZeroed(2 * sizeof(int));
        var root = _blocks.AllocatePointer(block);
        MemoryWatcher array = _plugin!.WatchArray<int>(2, root, 0);
        MemoryWatcher expected = _plugin.Watch(new ArraySource(_plugin.Memory.Remote, new((Memory.Address)root, 0), 2));
        _plugin.Watchers["array"] = array;
        _plugin.Watchers["expected"] = expected;
        MemoryWatcher[] watchers = [array, expected];
        Random random = new(20);
        List<string> done = [];

        // The steps that are in the table more than once run more often.
        (string Name, Action<int> Run)[] steps =
        [
            ("write", value => Marshal.WriteInt32(block, sizeof(int), value)),
            ("write", value => Marshal.WriteInt32(block, sizeof(int), value)),
            ("write", value => Marshal.WriteInt32(block, sizeof(int), value)),
            ("null pointer", _ => Marshal.WriteIntPtr(root, IntPtr.Zero)),
            ("good pointer", _ => Marshal.WriteIntPtr(root, block)),
            ("good pointer", _ => Marshal.WriteIntPtr(root, block)),
            ("fail action", value => Array.ForEach(watchers, watcher => watcher.FailAction = (MemoryWatcher.ReadFailAction)(value % 2))),
            ("enabled", value => Array.ForEach(watchers, watcher => watcher.Enabled = value > 0)),
            ("reset", _ => Array.ForEach(watchers, static watcher => watcher.Reset())),
            ("set a string", _ => Array.ForEach(watchers, static watcher => watcher.Current = "hp")),
            ("set an element", value => Array.ForEach(watchers, watcher => (watcher.Current as int[])?.SetValue(value, 1))),
            ("plugin update", _ => _plugin.Update()),
        ];

        for (int i = 0; i < 5000; i++)
        {
            var (name, run) = steps[random.Next(steps.Length)];
            int value = random.Next(3);
            run(value);
            done.Add($"{name} {value}");

            object?[] before = [array.Current, expected.Current];
            bool[] changed = [.. watchers.Select(watcher => watcher.Update(_game!))];

            Assert.That(
                Describe(array, changed[0], before[0]),
                Is.EqualTo(Describe(expected, changed[1], before[1])),
                () => string.Join(", ", done.Skip(done.Count - 20)));
        }
    }

    // An array a script keeps has the values of its own tick, because the reads don't write into an array the watcher returned.
    [Test]
    public void Update_ArraysKeptOverManyChanges_KeepTheirValues()
    {
        var block = _blocks.AllocateZeroed(sizeof(int));
        var watcher = _plugin!.WatchArray<int>(1, block);
        List<int[]?> kept = [];

        for (int i = 0; i < 6; i++)
        {
            Marshal.WriteInt32(block, i);
            _ = watcher.Update(_game!);
            _ = watcher.Update(_game!);
            kept.Add(watcher.Current);
        }

        Assert.That(kept, Is.EqualTo(new int[][] { [0], [1], [2], [3], [4], [5] }));
    }

    // SetZeroOrNull counts a failed 1st read as the 1st update, so the array of the next read is a change. DontUpdate doesn't count the
    // failed read, so the next read fills Current without a change.
    [Test]
    public void Update_AnArrayAfterAFailedFirstRead_IsAChangeWithSetZeroOrNullOnly()
    {
        var block = _blocks.Allocate(BitConverter.GetBytes(5));
        var root = _blocks.AllocatePointer(IntPtr.Zero);
        var clears = _plugin!.WatchArray<int>(1, root, 0);
        var keeps = _plugin.WatchArray<int>(1, root, 0);
        keeps.FailAction = MemoryWatcher.ReadFailAction.DontUpdate;

        var failed = (clears.Update(_game!), keeps.Update(_game!));
        Marshal.WriteIntPtr(root, block);
        var read = (clears.Update(_game!), keeps.Update(_game!));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(failed, Is.EqualTo((false, false)));
            Assert.That(read, Is.EqualTo((true, false)));
            Assert.That(clears.Old, Is.Null);
            Assert.That(keeps.Old, Is.Null);
            Assert.That(clears.Current, Is.EqualTo([5]));
            Assert.That(keeps.Current, Is.EqualTo([5]));
        }
    }

    // Each unmanaged type reads as its own array type and a change in the last element counts.
    [Test]
    public void Update_ArraysOfEachKindOfElement_FindAChangeInTheLastOne()
    {
        AssertChanges(false, true);
        AssertChanges((byte)1, (byte)255);
        AssertChanges(long.MinValue, long.MaxValue);
        AssertChanges(1.5f, float.NaN);
        AssertChanges(DayOfWeek.Monday, DayOfWeek.Friday);
        AssertChanges(new Position(1, 2), new Position(1, 3));
    }

    // A NaN doesn't equal itself with ==, but an array whose NaN stays isn't a change on each read.
    [Test]
    public void Update_AFloatArrayWithNaNThatStays_IsNotAChange()
    {
        var block = _blocks.Allocate([.. BitConverter.GetBytes(float.NaN), .. BitConverter.GetBytes(1f)]);
        var watcher = _plugin!.WatchArray<float>(2, block);
        _ = watcher.Update(_game!);
        float[]? first = watcher.Current;

        bool changed = watcher.Update(_game!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(changed, Is.False);
            Assert.That(watcher.Current, Is.SameAs(first));
        }
    }

    // A script list that updates a watcher of PluginBase.Watchers again doesn't read it, so Changed and both arrays stay.
    [Test]
    public void UpdateAll_AfterPluginUpdateInTheSameCycle_KeepsChangedAndBothArrays()
    {
        var block = _blocks.Allocate(BitConverter.GetBytes(5));
        var watcher = _plugin!.WatchArray<int>(1, block);
        _plugin.Watchers["items"] = watcher;
        MemoryWatcherList watchers = [watcher];
        _plugin.Update();
        watchers.UpdateAll(_game!);

        Marshal.WriteInt32(block, 6);
        _plugin.Update();
        Marshal.WriteInt32(block, 7);
        watchers.UpdateAll(_game!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(watcher.Changed, Is.True);
            Assert.That(watcher.Current, Is.EqualTo([6]));
            Assert.That(watcher.Old, Is.EqualTo([5]));
        }
    }

    // OnWatcherDataChanged fires once per change of the array and not for the updates with equal values.
    [Test]
    public void UpdateAll_AnArrayWatcherInAListWithAnEvent_RaisesItOncePerChange()
    {
        var block = _blocks.Allocate(BitConverter.GetBytes(5));
        MemoryWatcherList watchers = [_plugin!.WatchArray<int>(1, block)];
        List<object?> changes = [];
        watchers.OnWatcherDataChanged += watcher => changes.Add(watcher.Current);

        foreach (int value in new[] { 5, 6, 6, 7, 7 })
        {
            Marshal.WriteInt32(block, value);
            watchers.UpdateAll(_game!);
        }

        Assert.That(changes, Is.EqualTo(new int[][] { [6], [7] }));
    }

    // An update inside the interval or on a disabled watcher sets Changed to false and keeps both arrays.
    [Test]
    public void Update_AnArrayWatcherInsideTheIntervalOrDisabled_DoesntReadAndKeepsBothArrays()
    {
        var block = _blocks.Allocate(BitConverter.GetBytes(5));
        var waits = _plugin!.WatchArray<int>(1, block);
        var disabled = _plugin.WatchArray<int>(1, block);
        PluginArrayWatcher<int>[] watchers = [waits, disabled];
        Array.ForEach(watchers, watcher => watcher.Update(_game!));
        waits.UpdateInterval = TimeSpan.FromHours(1);
        Marshal.WriteInt32(block, 6);
        Array.ForEach(watchers, watcher => watcher.Update(_game!));
        disabled.Enabled = false;

        Marshal.WriteInt32(block, 7);
        Array.ForEach(watchers, watcher => watcher.Update(_game!));

        using (Assert.EnterMultipleScope())
        {
            foreach (var watcher in watchers)
            {
                Assert.That(watcher.Changed, Is.False);
                Assert.That(watcher.Current, Is.EqualTo([6]));
                Assert.That(watcher.Old, Is.EqualTo([5]));
            }
        }
    }

    // current["items"] is null until a read works and then the same object as the typed Current.
    [Test]
    public void MapTo_AnArrayWatcher_WritesTheArrayObjectOfCurrent()
    {
        var block = _blocks.Allocate(BitConverter.GetBytes(5));
        var root = _blocks.AllocatePointer(IntPtr.Zero);
        var watcher = _plugin!.WatchArray<int>(1, root, 0);
        _plugin.Watchers["items"] = watcher;
        Dictionary<string, object?> current = [];

        _plugin.Update();
        _plugin.Watchers.MapTo(current);
        object? before = current["items"];
        Marshal.WriteIntPtr(root, block);
        _plugin.Update();
        _plugin.Watchers.MapTo(current);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(before, Is.Null);
            Assert.That(watcher.Current, Is.EqualTo([5]));
            Assert.That(current["items"], Is.SameAs(watcher.Current));
        }
    }

    // A negative length fails at the call for an address and for a path in the main module.
    [Test]
    public void WatchArrayAndWatchString_ANegativeLength_ThrowArgumentOutOfRange()
    {
        var block = _blocks.Allocate(BitConverter.GetBytes(5));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => _plugin!.WatchArray<int>(-1, block), Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(() => _plugin!.WatchString(-1, ReadStringType.UTF8, block), Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(() => _plugin!.WatchArray<int>(-1, 0), Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(
                () => _plugin!.WatchString(-1, ReadStringType.UTF16, 0),
                Throws.TypeOf<ArgumentOutOfRangeException>());
        }
    }

    // A UTF-16 string with a surrogate pair reads whole and a change of only the 2nd half of the pair is a change.
    [Test]
    public void WatchString_AnEmojiThatChangesInItsLowSurrogate_RaisesOnChangedOnce()
    {
        var block = _blocks.Allocate([.. Encoding.Unicode.GetBytes("a\U0001F600"), 0, 0]);
        StringWatcher watcher = _plugin!.WatchString(4, ReadStringType.UTF16, block);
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

    private void AssertChanges<T>(T first, T second)
        where T : unmanaged
    {
        T[] before = [first, first, first];
        T[] after = [first, first, second];
        var block = _blocks.Allocate(MemoryMarshal.AsBytes(before.AsSpan()).ToArray());
        var watcher = _plugin!.WatchArray<T>(3, block);
        _ = watcher.Update(_game!);

        byte[] bytes = MemoryMarshal.AsBytes(after.AsSpan()).ToArray();
        Marshal.Copy(bytes, 0, block, bytes.Length);
        bool changed = watcher.Update(_game!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(changed, Is.True);
            Assert.That(watcher.Old, Is.EqualTo(before));
            Assert.That(watcher.Current, Is.EqualTo(after));
        }
    }

    private static string Describe(MemoryWatcher watcher, bool changed, object? before)
    {
        bool sameObject = ReferenceEquals(watcher.Current, before);

        return $"{changed} {watcher.Changed} {Text(watcher.Old)} -> {Text(watcher.Current)}, same object: {sameObject}";
    }

    private static string Text(object? value)
    {
        return value is int[] values ? string.Join(",", values) : value?.ToString() ?? "null";
    }
}

// Create the watcher of WatchArray, which PluginBase.Watch wraps in a PluginWatcher.
file sealed class ArraySource(Memory.IMemory memory, Memory.PointerPath path, int length) : IWatcherSource
{
    public Watcher CreateWatcher(ITickCounter ticks)
    {
        return new Memory.Watching.ArrayWatcher<int>(ticks, memory, path, length);
    }
}

file readonly record struct Position(float X, float Y);
