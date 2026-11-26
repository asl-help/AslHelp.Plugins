using AslHelp.Engines;
using AslHelp.Plugins.Members;
using AslHelp.Plugins.Tests.Sample;
using AslHelp.Plugins.Watching;
using LiveSplit.ComponentUtil;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Dynamic;
using System.IO;
using System.Runtime.InteropServices;
using ITickCounter = AslHelp.Memory.Watching.ITickCounter;
using Watcher = AslHelp.Memory.Watching.Watcher;

namespace AslHelp.Plugins.Tests.Watching;

public sealed class WatcherRegistryTests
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

    // A script assigns a chain through dynamic like any source, so the list adds a plugin watcher with the name.
    [Test]
    public void Indexer_AChain_RegistersANamedPluginWatcher()
    {
        dynamic plugin = _plugin!;
        dynamic root = new MemberChain(SampleObject.CreateWorld().Path);

        plugin.Watchers["health"] = root.Player.Health;
        object watcher = plugin.Watchers["health"];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(watcher, Is.TypeOf<PluginWatcher>());
            Assert.That(((MemoryWatcher)watcher).Name, Is.EqualTo("health"));
            Assert.That(_plugin!.Watchers, Has.Count.EqualTo(1));
        }
    }

    // A LiveSplit watcher goes in as it is, so the script gets back the object it assigned with the name set.
    [Test]
    public void Indexer_ALiveSplitWatcher_KeepsTheSameWatcherAndSetsItsName()
    {
        MemoryWatcher<int> watcher = new(_blocks.Allocate(BitConverter.GetBytes(5)));

        _plugin!.Watchers["lives"] = watcher;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_plugin.Watchers["lives"], Is.SameAs(watcher));
            Assert.That(watcher.Name, Is.EqualTo("lives"));
        }
    }

    // A LiveSplit watcher that's also a source goes in as it is, so CreateWatcher doesn't run.
    [Test]
    public void Indexer_ALiveSplitWatcherThatIsAlsoASource_TakesTheWatcher()
    {
        SourceWatcher watcher = new();

        _plugin!.Watchers["hp"] = watcher;

        Assert.That(_plugin.Watchers["hp"], Is.SameAs(watcher));
    }

    // Helper.Update() updates a LiveSplit watcher of the list with the game of the script.
    [Test]
    public void Update_APlainLiveSplitWatcher_UpdatesWithHelperUpdate()
    {
        MemoryWatcher<int> watcher = new(_blocks.Allocate(BitConverter.GetBytes(5)));
        _plugin!.Watchers["lives"] = watcher;

        _plugin.Update();

        Assert.That(watcher.Current, Is.EqualTo(5));
    }

    // The registry compares names ordinally like the members of current. Its message has the name.
    [Test]
    public void Indexer_AnUnknownName_ThrowsWithTheName()
    {
        _plugin!.Watchers["hp"] = new FakeWatcherSource<int>(1);

        Assert.That(() => _plugin.Watchers["Hp"], Throws.TypeOf<KeyNotFoundException>().With.Message.EqualTo(SR.FormatWatcherNotFound("Hp")));
    }

    // The message has the type of the wrong value. A watcher of AslHelp.Memory isn't a LiveSplit watcher, so it fails too.
    [Test]
    public void Indexer_AValueThatIsntAWatcher_ThrowsWithTheType()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => _plugin!.Watchers["hp"] = "hp", Throws.ArgumentException.With.Message.Contains("String"));
            Assert.That(
                () => _plugin!.Watchers["hp"] = new FakeWatcher<int>(new ZeroTicks()),
                Throws.ArgumentException.With.Message.Contains("FakeWatcher"));
        }
    }

    // init {} can set a name again, so the list keeps 1 watcher and MapTo writes the value of the newer one.
    [Test]
    public void Indexer_ANameSetTwice_ReplacesTheWatcher()
    {
        Dictionary<string, object?> current = [];

        _plugin!.Watchers["hp"] = new FakeWatcherSource<int>(1);
        _plugin.Watchers["hp"] = new FakeWatcherSource<int>(2);
        _plugin.Update();
        _plugin.Watchers.MapTo(current);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_plugin.Watchers, Has.Count.EqualTo(1));
            Assert.That(current, Is.EqualTo(new Dictionary<string, object?> { ["hp"] = 2 }));
        }
    }

    // A source that throws leaves the old watcher, because the list creates the new one first.
    [Test]
    public void Indexer_ASourceThatThrows_KeepsTheOldWatcher()
    {
        _plugin!.Watchers["hp"] = new FakeWatcherSource<int>(1);
        object watcher = _plugin.Watchers["hp"];

        Assert.That(() => _plugin.Watchers["hp"] = new ThrowingSource(), Throws.InvalidOperationException);
        Assert.That(_plugin.Watchers["hp"], Is.SameAs(watcher));
    }

    // A script reads the watcher through dynamic with the members of LiveSplit's MemoryWatcher.
    [Test]
    public void Current_AfterUpdate_GivesCurrentOldAndChanged()
    {
        dynamic plugin = _plugin!;
        FakeWatcherSource<int> source = new(1);
        plugin.Watchers["hp"] = source;
        dynamic watcher = plugin.Watchers["hp"];
        plugin.Update();
        int first = watcher.Current;

        source.Created[0].Value = 2;
        plugin.Update();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first, Is.EqualTo(1));
            Assert.That((int)watcher.Current, Is.EqualTo(2));
            Assert.That((int)watcher.Old, Is.EqualTo(1));
            Assert.That((bool)watcher.Changed, Is.True);
        }
    }

    // MapTo only copies the values of the last update, so it doesn't read. A LiveSplit watcher gets its member too.
    [Test]
    public void MapTo_AfterUpdate_WritesEveryValueWithoutARead()
    {
        FakeWatcherSource<int> source = new(1);
        _plugin!.Watchers["hp"] = source;
        _plugin.Watchers["lives"] = new MemoryWatcher<int>(_blocks.Allocate(BitConverter.GetBytes(5)));
        Dictionary<string, object?> current = [];

        _plugin.Update();
        _plugin.Watchers.MapTo(current);
        _plugin.Watchers.MapTo(current);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(current, Is.EqualTo(new Dictionary<string, object?> { ["hp"] = 1, ["lives"] = 5 }));
            Assert.That(source.Created[0].Reads, Is.EqualTo(1));
        }
    }

    // MapTo writes under the registered name, so a script that renames the watcher later doesn't move its member.
    [Test]
    public void MapTo_AWatcherRenamedAfterTheSet_WritesTheRegisteredName()
    {
        _plugin!.Watchers["hp"] = new FakeWatcherSource<int>(1);
        ((MemoryWatcher)_plugin.Watchers["hp"]).Name = "health";
        Dictionary<string, object?> current = [];

        RunTick(current);

        Assert.That(current, Is.EqualTo(new Dictionary<string, object?> { ["hp"] = 1 }));
    }

    // A replaced name keeps its place, so the registry enumerates in the order of the 1st set.
    [Test]
    public void GetEnumerator_AReplacedName_KeepsTheOrderOfTheFirstSet()
    {
        _plugin!.Watchers["hp"] = new FakeWatcherSource<int>(1);
        _plugin.Watchers["mp"] = new FakeWatcherSource<int>(2);
        _plugin.Watchers["sp"] = new FakeWatcherSource<int>(3);
        _plugin.Watchers["hp"] = new FakeWatcherSource<int>(4);
        List<string?> names = [];

        foreach (var watcher in _plugin.Watchers)
        {
            names.Add(watcher.Name);
        }

        Assert.That(names, Is.EqualTo(["hp", "mp", "sp"]));
    }

    // ResetAll resets plugin and LiveSplit watchers alike, so the next update fills them without a change.
    [Test]
    public void ResetAll_AfterAChange_TheNextUpdateIsNotAChange()
    {
        var block = _blocks.Allocate(BitConverter.GetBytes(5));
        FakeWatcherSource<int> source = new(1);
        _plugin!.Watchers["hp"] = source;
        _plugin.Watchers["lives"] = new MemoryWatcher<int>(block);
        var hp = (MemoryWatcher)_plugin.Watchers["hp"];
        var lives = (MemoryWatcher)_plugin.Watchers["lives"];
        _plugin.Update();

        source.Created[0].Value = 2;
        Marshal.WriteInt32(block, 6);
        _plugin.Watchers.ResetAll();
        _plugin.Update();

        using (Assert.EnterMultipleScope())
        {
            Assert.That((hp.Changed, lives.Changed), Is.EqualTo((false, false)));
            Assert.That((hp.Current, lives.Current), Is.EqualTo((2, 6)));
        }
    }

    // current is an ExpandoObject in LiveSplit. A null value still gets its member.
    [Test]
    public void MapTo_AnExpandoObject_WritesEveryValueUnderItsName()
    {
        dynamic plugin = _plugin!;
        dynamic current = new ExpandoObject();
        plugin.Watchers["hp"] = new FakeWatcherSource<int>(100);
        plugin.Watchers["level"] = new FakeWatcherSource<string>("Hub");
        plugin.Watchers["boss"] = new FakeWatcherSource<string>(null);

        plugin.Update();
        plugin.Watchers.MapTo(current);

        Assert.That(
            (IDictionary<string, object?>)current,
            Is.EquivalentTo(new Dictionary<string, object?> { ["hp"] = 100, ["level"] = "Hub", ["boss"] = null }));
    }

    // An equal value keeps its box, so MapTo doesn't box an int again every tick.
    [Test]
    public void MapTo_AnUnchangedValue_KeepsTheSameBox()
    {
        FakeWatcherSource<int> source = new(1000);
        _plugin!.Watchers["hp"] = source;
        Dictionary<string, object?> current = [];

        RunTick(current);
        var first = current["hp"];
        RunTick(current);
        var second = current["hp"];
        source.Created[0].Value = 1001;
        RunTick(current);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(second, Is.SameAs(first));
            Assert.That(current["hp"], Is.EqualTo(1001));
        }
    }

    // A watcher that throws doesn't stop the round, so the values of the script are all of 1 tick. Update throws its exception
    // once the watchers after it and the file watchers updated.
    [Test]
    public void Update_AWatcherThatThrowsInTheMiddle_UpdatesTheOtherWatchersAndThrows()
    {
        string path = Path.Combine(TestContext.CurrentContext.WorkDirectory, Guid.NewGuid().ToString("N") + ".log");
        File.WriteAllText(path, "a\n");
        var file = _plugin!.WatchFile(path);
        FakeWatcherSource<int> first = new(1);
        _plugin!.Watchers["first"] = first;
        _plugin.Watchers["middle"] = new ThrowOnSecondReadSource();
        FakeWatcherSource<int> last = new(3);
        _plugin.Watchers["last"] = last;
        Dictionary<string, object?> current = [];
        RunTick(current);

        first.Created[0].Value = 10;
        last.Created[0].Value = 30;
        File.AppendAllText(path, "b\n");

        try
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(_plugin.Update, Throws.InvalidOperationException.With.Message.EqualTo("The pipe is closed."));
                _plugin.Watchers.MapTo(current);
                Assert.That(current, Is.EqualTo(new Dictionary<string, object?> { ["first"] = 10, ["middle"] = 2, ["last"] = 30 }));
                Assert.That(file.Current, Is.EqualTo("b"));
            }
        }
        finally
        {
            File.Delete(path);
        }
    }

    // The exception of Update is the one of the 1st watcher that threw.
    [Test]
    public void Update_TwoWatchersThatThrow_ThrowsTheExceptionOfTheFirst()
    {
        _plugin!.Watchers["first"] = new ThrowOnSecondReadSource("first");
        _plugin.Watchers["second"] = new ThrowOnSecondReadSource("second");
        _plugin.Update();

        Assert.That(_plugin.Update, Throws.InvalidOperationException.With.Message.EqualTo("first"));
    }

    // EqualityComparer treats NaN as equal to NaN, so a NaN that stays doesn't box again every tick.
    [Test]
    public void MapTo_ANaNThatStays_KeepsTheSameBox()
    {
        _plugin!.Watchers["speed"] = new FakeWatcherSource<double>(double.NaN);
        Dictionary<string, object?> current = [];

        RunTick(current);
        var first = current["speed"];
        RunTick(current);

        Assert.That(current["speed"], Is.SameAs(first));
    }

    // A nullable value starts as null and can go back to null, so MapTo writes null both times.
    [Test]
    public void MapTo_ANullableThatGoesNullValueNull_WritesEachValue()
    {
        FakeWatcherSource<int?> source = new(null);
        _plugin!.Watchers["level"] = source;
        Dictionary<string, object?> current = [];
        List<object?> written = [];

        foreach (int? value in new int?[] { null, 5, null })
        {
            source.Created[0].Value = value;
            RunTick(current);
            written.Add(current["level"]);
        }

        Assert.That(written, Is.EqualTo(new object?[] { null, 5, null }));
    }

    // The value of a Watcher<int> under a generic base with another type argument reaches MapTo.
    [Test]
    public void MapTo_AWatcherUnderAnotherGenericBase_WritesItsValue()
    {
        Dictionary<string, object?> current = [];

        _plugin!.Watchers["count"] = new TaggedSource();
        RunTick(current);

        Assert.That(current["count"], Is.EqualTo(7));
    }

    // 10000 watchers with names outside ASCII each reach their own member of current.
    [Test]
    public void MapTo_ManyWatchersWithUnicodeNames_WritesEveryValue()
    {
        const int Count = 10_000;

        Dictionary<string, object?> current = [];
        for (int i = 0; i < Count; i++)
        {
            _plugin!.Watchers[$"hp-ü-日本-{i}"] = new FakeWatcherSource<int>(i);
        }

        RunTick(current);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(current, Has.Count.EqualTo(Count));
            Assert.That(current["hp-ü-日本-9999"], Is.EqualTo(9999));
        }
    }

    // current is an ExpandoObject in LiveSplit, so current.pos.X reads a member of the struct.
    [Test]
    public void MapTo_AChainOfAStruct_WritesMembersByName()
    {
        dynamic plugin = _plugin!;
        dynamic root = new MemberChain(SampleObject.CreateWorld().Path);
        dynamic current = new ExpandoObject();

        plugin.Watchers["pos"] = root.Player.Position;
        plugin.Update();
        plugin.Watchers.MapTo(current);

        Assert.That((float)current.pos.X, Is.EqualTo(1f));
    }

    // A path is a watcher source on its own, so its struct value converts like the value of a chain.
    [Test]
    public void MapTo_APathOfAStructWithoutAChain_WritesMembersByName()
    {
        var path = SampleObject.CreateWorld().Path.Member("Player").Unwrap().Member("Position").Unwrap();
        dynamic current = new ExpandoObject();

        _plugin!.Watchers["pos"] = path;
        RunTick(current);

        Assert.That((float)current.pos.X, Is.EqualTo(1f));
    }

    private void RunTick(IDictionary<string, object?> current)
    {
        _plugin!.Update();
        _plugin.Watchers.MapTo(current);
    }
}

file sealed class ZeroTicks : ITickCounter
{
    public long Value => 0;
}

file sealed class SourceWatcher() : MemoryWatcher<int>(IntPtr.Zero), IWatcherSource
{
    public Watcher CreateWatcher(ITickCounter ticks)
    {
        throw new InvalidOperationException("CreateWatcher ran.");
    }
}

file sealed class ThrowingSource : IWatcherSource
{
    public Watcher CreateWatcher(ITickCounter ticks)
    {
        throw new InvalidOperationException("The member isn't there.");
    }
}

// Read 2 on the 1st read and throw on every read after it.
file sealed class ThrowOnSecondReadSource(string message = "The pipe is closed.") : IWatcherSource
{
    public Watcher CreateWatcher(ITickCounter ticks)
    {
        return new ThrowOnSecondReadWatcher(ticks, message);
    }
}

file sealed class ThrowOnSecondReadWatcher(ITickCounter ticks, string message) : Memory.Watching.Watcher<int>(ticks)
{
    private bool _read;

    protected override Result<int> Read()
    {
        if (_read)
        {
            throw new InvalidOperationException(message);
        }

        _read = true;

        return 2;
    }
}

file sealed class TaggedSource : IWatcherSource
{
    public Watcher CreateWatcher(ITickCounter ticks)
    {
        return new TaggedWatcher(ticks);
    }
}

file abstract class TaggedWatcherBase<TTag>(ITickCounter ticks) : Memory.Watching.Watcher<int>(ticks);

file sealed class TaggedWatcher(ITickCounter ticks) : TaggedWatcherBase<string>(ticks)
{
    protected override Result<int> Read()
    {
        return 7;
    }
}
