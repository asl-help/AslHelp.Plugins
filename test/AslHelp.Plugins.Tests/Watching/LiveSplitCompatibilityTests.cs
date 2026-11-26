using AslHelp.Memory;
using LiveSplit.ComponentUtil;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace AslHelp.Plugins.Tests.Watching;

public sealed class LiveSplitCompatibilityTests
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

    // A list of the script never calls Helper.Update(), so each UpdateAll reads every plugin watcher and gets each change.
    [Test]
    public void UpdateAll_AMixedListWithoutHelperUpdate_GetsEveryChange()
    {
        var number = _blocks.Allocate(BitConverter.GetBytes(5));
        var text = _blocks.Allocate([.. Encoding.UTF8.GetBytes("hp"), 0]);
        FakeWatcherSource<int> source = new(1);
        var hp = _plugin!.Watch<int>(number);
        var name = _plugin.WatchString(text, ReadStringType.UTF8, 3);
        var chain = _plugin.Watch(source);
        MemoryWatcher<int> lives = new(number);
        MemoryWatcherList watchers = [hp, name, chain, lives];
        watchers.UpdateAll(_game!);

        Marshal.WriteInt32(number, 6);
        Marshal.Copy(Encoding.UTF8.GetBytes("mp"), 0, text, 2);
        source.Created[0].Value = 2;
        watchers.UpdateAll(_game!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((hp.Changed, name.Changed, chain.Changed, lives.Changed), Is.EqualTo((true, true, true, true)));
            Assert.That((hp.Current, name.Current, chain.Current, lives.Current), Is.EqualTo((6, "mp", 2, 6)));
            Assert.That((hp.Old, name.Old, chain.Old, lives.Old), Is.EqualTo((5, "hp", 1, 5)));
        }
    }

    // ResetAll resets plugin and LiveSplit watchers alike, so the next update fills them without a change or an event.
    [Test]
    public void ResetAll_AMixedList_TheNextUpdateIsNotAChange()
    {
        var number = _blocks.Allocate(BitConverter.GetBytes(5));
        var text = _blocks.Allocate([.. Encoding.UTF8.GetBytes("hp"), 0]);
        var hp = _plugin!.Watch<int>(number);
        var name = _plugin.WatchString(text, ReadStringType.UTF8, 3);
        MemoryWatcher<int> lives = new(number);
        MemoryWatcherList watchers = [hp, name, lives];
        watchers.UpdateAll(_game!);
        List<string> events = [];
        hp.OnChanged += (old, current) => events.Add("hp");
        name.OnChanged += (old, current) => events.Add("name");

        Marshal.WriteInt32(number, 6);
        Marshal.Copy(Encoding.UTF8.GetBytes("mp"), 0, text, 2);
        watchers.ResetAll();
        var afterReset = (hp.Current, name.Current, lives.Current);
        watchers.UpdateAll(_game!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(afterReset, Is.EqualTo((0, null as string, 0)));
            Assert.That((hp.Changed, name.Changed, lives.Changed), Is.EqualTo((false, false, false)));
            Assert.That((hp.Current, name.Current, lives.Current), Is.EqualTo((6, "mp", 6)));
            Assert.That(events, Is.Empty);
        }
    }

    // SetZeroOrNull clears a string to null and raises the event of StringWatcher with the old text.
    [Test]
    public void Update_AFailedStringReadWithSetZeroOrNull_SetsNullAndRaisesOnChanged()
    {
        var root = _blocks.AllocatePointer(_blocks.Allocate([.. Encoding.UTF8.GetBytes("hp"), 0]));
        StringWatcher watcher = _plugin!.WatchString(new DeepPointer(root, 0), ReadStringType.UTF8, 3);
        watcher.FailAction = MemoryWatcher.ReadFailAction.SetZeroOrNull;
        List<(string Old, string Current)> changes = [];
        watcher.OnChanged += (old, current) => changes.Add((old, current));
        _ = watcher.Update(_game!);

        Marshal.WriteIntPtr(root, IntPtr.Zero);
        bool cleared = watcher.Update(_game!);
        bool clearedAgain = watcher.Update(_game!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((cleared, clearedAgain), Is.EqualTo((true, false)));
            Assert.That((watcher.Current, watcher.Old), Is.EqualTo((null as string, null as string)));
            Assert.That(changes, Is.EqualTo([("hp", null as string)]));
        }
    }

    // An Address of AslHelp.Memory is a pointer too, so Watch fails at once like for IntPtr and not with a cast error in a later update.
    [Test]
    public void Watch_AnAddressType_ThrowsWithReadPointer()
    {
        var block = _blocks.Allocate(BitConverter.GetBytes(0x1234L));

        Assert.That(
            () => _plugin!.Watch<Address>(block),
            Throws.InvalidOperationException.With.Message.EqualTo(SR.FormatWatchPointerType("Address")));
    }
}
