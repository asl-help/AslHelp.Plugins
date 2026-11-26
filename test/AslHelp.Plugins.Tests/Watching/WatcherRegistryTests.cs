using AslHelp.Engines;
using AslHelp.Memory;
using AslHelp.Memory.Watching;
using AslHelp.Plugins.Members;
using AslHelp.Plugins.Tests.Sample;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Dynamic;

namespace AslHelp.Plugins.Tests.Watching;

public sealed class WatcherRegistryTests
{
    // The created watcher reads again only after Update, so it got the tick counter of the plugin.
    [Test]
    public void Indexer_AWatcherSource_CreatesTheWatcherWithThePluginTicks()
    {
        var plugin = InitializedPlugin();
        FakeWatcherSource<int> source = new(1);

        plugin.Watchers["hp"] = source;
        var watcher = source.Created[0];
        _ = watcher.Current;
        _ = watcher.Current;
        int readsInTick = watcher.Reads;
        plugin.Update();
        _ = watcher.Current;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plugin.Watchers["hp"], Is.SameAs(watcher));
            Assert.That(readsInTick, Is.EqualTo(1));
            Assert.That(watcher.Reads, Is.EqualTo(2));
        }
    }

    // A watcher goes in as it is, so the script gets back the object it assigned.
    [Test]
    public void Indexer_AWatcher_ReturnsTheSameWatcher()
    {
        var plugin = InitializedPlugin();
        FakeWatcher<int> watcher = new(new ZeroTicks());

        plugin.Watchers["hp"] = watcher;

        Assert.That(plugin.Watchers["hp"], Is.SameAs(watcher));
    }

    // The registry compares keys ordinally, like the members of current.
    [Test]
    public void Indexer_AnUnknownName_ThrowsWithTheName()
    {
        var plugin = InitializedPlugin();
        plugin.Watchers["hp"] = new FakeWatcherSource<int>(1);

        Assert.That(() => plugin.Watchers["Hp"], Throws.TypeOf<KeyNotFoundException>().With.Message.Contains("Hp"));
    }

    // The message has the type of the wrong value, so the script author sees what got assigned.
    [Test]
    public void Indexer_AValueThatIsntAWatcher_ThrowsWithTheType()
    {
        var plugin = InitializedPlugin();

        Assert.That(() => plugin.Watchers["hp"] = "hp", Throws.ArgumentException.With.Message.Contains("String"));
    }

    // init {} can set a name again and MapTo writes the value of the newer watcher.
    [Test]
    public void Indexer_ANameSetTwice_ReplacesTheWatcher()
    {
        var plugin = InitializedPlugin();
        Dictionary<string, object?> current = [];

        plugin.Watchers["hp"] = new FakeWatcherSource<int>(1);
        plugin.Watchers["hp"] = new FakeWatcherSource<int>(2);
        plugin.Watchers.MapTo(current);

        Assert.That(current, Is.EqualTo(new Dictionary<string, object?> { ["hp"] = 2 }));
    }

    // 2 reads of Current and MapTo in the same tick read the watcher once.
    [Test]
    public void Current_TwiceInOneTick_ReadsOnce()
    {
        var plugin = InitializedPlugin();
        FakeWatcherSource<int> source = new(1);
        plugin.Watchers["hp"] = source;
        var watcher = source.Created[0];

        _ = watcher.Current;
        _ = watcher.Current;
        plugin.Watchers.MapTo(new Dictionary<string, object?>());

        Assert.That(watcher.Reads, Is.EqualTo(1));
    }

    // Update only moves the tick, so a watcher without a check that nothing uses never reads.
    [Test]
    public void Update_WithoutAUse_ReadsNothing()
    {
        var plugin = InitializedPlugin();
        FakeWatcher<int> watcher = new(new ZeroTicks());
        plugin.Watchers["hp"] = watcher;

        plugin.Update();
        plugin.Update();
        plugin.Update();

        Assert.That(watcher.Reads, Is.Zero);
    }

    // A script reads the watcher through dynamic, with the same members as LiveSplit's MemoryWatcher.
    [Test]
    public void Current_AfterUpdate_ReadsAgainAndKeepsOld()
    {
        dynamic plugin = InitializedPlugin();
        FakeWatcherSource<int> source = new(1);
        plugin.Watchers["hp"] = source;
        dynamic watcher = plugin.Watchers["hp"];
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

    // current is an ExpandoObject in LiveSplit. A null value still gets its member.
    [Test]
    public void MapTo_AnExpandoObject_WritesEveryValueUnderItsName()
    {
        dynamic plugin = InitializedPlugin();
        dynamic current = new ExpandoObject();
        plugin.Watchers["hp"] = new FakeWatcherSource<int>(100);
        plugin.Watchers["level"] = new FakeWatcherSource<string>("Hub");
        plugin.Watchers["boss"] = new FakeWatcherSource<string>(null);

        plugin.Watchers.MapTo(current);

        Assert.That(
            (IDictionary<string, object?>)current,
            Is.EquivalentTo(new Dictionary<string, object?> { ["hp"] = 100, ["level"] = "Hub", ["boss"] = null }));
    }

    // An equal value keeps its box, so MapTo doesn't box an int again every tick.
    [Test]
    public void MapTo_AnUnchangedValue_KeepsTheSameBox()
    {
        var plugin = InitializedPlugin();
        FakeWatcherSource<int> source = new(1000);
        plugin.Watchers["hp"] = source;
        Dictionary<string, object?> current = [];

        plugin.Watchers.MapTo(current);
        var first = current["hp"];
        plugin.Update();
        plugin.Watchers.MapTo(current);
        var second = current["hp"];
        source.Created[0].Value = 1001;
        plugin.Update();
        plugin.Watchers.MapTo(current);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(second, Is.SameAs(first));
            Assert.That(current["hp"], Is.EqualTo(1001));
        }
    }

    // A watcher with FailAction.Throw throws its own exception out of MapTo.
    [Test]
    public void MapTo_AWatcherThatThrows_ThrowsItsException()
    {
        var plugin = InitializedPlugin();
        FakeWatcherSource<int> source = new(1);
        plugin.Watchers["hp"] = source;
        var watcher = source.Created[0];
        watcher.FailAction = FailAction.Throw;
        watcher.ReadError = new FakeError("The pointer is 0.");

        Assert.That(
            () => plugin.Watchers.MapTo(new Dictionary<string, object?>()),
            Throws.InvalidOperationException.With.Message.Contains("The pointer is 0."));
    }

    // MapTo stops at the watcher that throws, so the watchers before it get the new value and the watchers after it keep the old
    // value.
    [Test]
    public void MapTo_AWatcherThatThrowsInTheMiddle_WritesOnlyTheWatchersBeforeIt()
    {
        var plugin = InitializedPlugin();
        FakeWatcherSource<int> first = new(1);
        FakeWatcherSource<int> middle = new(2);
        FakeWatcherSource<int> last = new(3);
        plugin.Watchers["first"] = first;
        plugin.Watchers["middle"] = middle;
        plugin.Watchers["last"] = last;
        Dictionary<string, object?> current = [];
        plugin.Watchers.MapTo(current);

        first.Created[0].Value = 10;
        middle.Created[0].FailAction = FailAction.Throw;
        middle.Created[0].ReadError = new FakeError("The pointer is 0.");
        last.Created[0].Value = 30;
        plugin.Update();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => plugin.Watchers.MapTo(current), Throws.InvalidOperationException);
            Assert.That(current, Is.EqualTo(new Dictionary<string, object?> { ["first"] = 10, ["middle"] = 2, ["last"] = 3 }));
        }
    }

    // EqualityComparer treats NaN as equal to NaN, so a NaN that stays doesn't box again every tick.
    [Test]
    public void MapTo_ANaNThatStays_KeepsTheSameBox()
    {
        var plugin = InitializedPlugin();
        plugin.Watchers["speed"] = new FakeWatcherSource<double>(double.NaN);
        Dictionary<string, object?> current = [];

        plugin.Watchers.MapTo(current);
        var first = current["speed"];
        plugin.Update();
        plugin.Watchers.MapTo(current);

        Assert.That(current["speed"], Is.SameAs(first));
    }

    // A nullable value starts as null and can go back to null, so MapTo writes null both times.
    [Test]
    public void MapTo_ANullableThatGoesNullValueNull_WritesEachValue()
    {
        var plugin = InitializedPlugin();
        FakeWatcherSource<int?> source = new(null);
        plugin.Watchers["level"] = source;
        Dictionary<string, object?> current = [];
        List<object?> written = [];

        foreach (int? value in new int?[] { null, 5, null })
        {
            source.Created[0].Value = value;
            plugin.Update();
            plugin.Watchers.MapTo(current);
            written.Add(current["level"]);
        }

        Assert.That(written, Is.EqualTo(new object?[] { null, 5, null }));
    }

    // MapTo finds Watcher<int> through a generic base with a different type argument.
    [Test]
    public void MapTo_AWatcherUnderAnotherGenericBase_WritesItsValue()
    {
        var plugin = InitializedPlugin();
        Dictionary<string, object?> current = [];

        plugin.Watchers["count"] = new TaggedWatcher(new ZeroTicks());
        plugin.Watchers.MapTo(current);

        Assert.That(current["count"], Is.EqualTo(7));
    }

    // A watcher that's also a source goes in as it is, so CreateWatcher doesn't run.
    [Test]
    public void Indexer_AWatcherThatIsAlsoASource_TakesTheWatcher()
    {
        var plugin = InitializedPlugin();
        SourceWatcher watcher = new(new ZeroTicks());

        plugin.Watchers["hp"] = watcher;

        Assert.That(plugin.Watchers["hp"], Is.SameAs(watcher));
    }

    // A source that throws leaves the old watcher, because the registry creates the new one first.
    [Test]
    public void Indexer_ASourceThatThrows_KeepsTheOldWatcher()
    {
        var plugin = InitializedPlugin();
        FakeWatcherSource<int> source = new(1);
        plugin.Watchers["hp"] = source;

        Assert.That(() => plugin.Watchers["hp"] = new ThrowingSource(), Throws.InvalidOperationException);
        Assert.That(plugin.Watchers["hp"], Is.SameAs(source.Created[0]));
    }

    // 10000 watchers with non-ASCII keys each reach their own member of current.
    [Test]
    public void MapTo_ManyWatchersWithUnicodeNames_WritesEveryValue()
    {
        const int Count = 10_000;

        var plugin = InitializedPlugin();
        Dictionary<string, object?> current = [];
        for (int i = 0; i < Count; i++)
        {
            plugin.Watchers[$"hp-ü-日本-{i}"] = new FakeWatcherSource<int>(i);
        }

        plugin.Watchers.MapTo(current);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(current, Has.Count.EqualTo(Count));
            Assert.That(current["hp-ü-日本-9999"], Is.EqualTo(9999));
        }
    }

    // A script assigns a chain through dynamic like any source, so the registry creates its watcher with the plugin ticks.
    [Test]
    public void Indexer_AChain_RegistersItsWatcher()
    {
        dynamic plugin = InitializedPlugin();
        dynamic root = new MemberChain(SampleObject.CreateWorld().Path);
        Dictionary<string, object?> current = [];

        plugin.Watchers["health"] = root.Player.Health;
        plugin.Watchers.MapTo(current);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plugin.Watchers["health"], Is.InstanceOf<Watcher<object?>>());
            Assert.That(current["health"], Is.EqualTo(100));
        }
    }

    // current is an ExpandoObject in LiveSplit, so current.pos.X reads a member of the struct.
    [Test]
    public void MapTo_AChainOfAStruct_WritesMembersByName()
    {
        dynamic plugin = InitializedPlugin();
        dynamic root = new MemberChain(SampleObject.CreateWorld().Path);
        dynamic current = new ExpandoObject();

        plugin.Watchers["pos"] = root.Player.Position;
        plugin.Watchers.MapTo(current);

        Assert.That((float)current.pos.X, Is.EqualTo(1f));
    }

    // A path is a watcher source on its own, so its struct value converts in MapTo like the value of a chain.
    [Test]
    public void MapTo_APathOfAStructWithoutAChain_WritesMembersByName()
    {
        var plugin = InitializedPlugin();
        var path = SampleObject.CreateWorld().Path.Member("Player").Unwrap().Member("Position").Unwrap();
        dynamic current = new ExpandoObject();

        plugin.Watchers["pos"] = path;
        plugin.Watchers.MapTo(current);

        Assert.That((float)current.pos.X, Is.EqualTo(1f));
    }

    private static FakePlugin InitializedPlugin()
    {
        FakePlugin plugin = new(new FakeScriptHost());
        plugin.Initialize();

        return plugin;
    }
}

file sealed class ZeroTicks : ITickCounter
{
    public long Value => 0;
}

file abstract class TaggedWatcherBase<TTag>(ITickCounter ticks) : Watcher<int>(ticks, new BufferMemory(Address.Zero, [], MemoryLayout.X64));

file sealed class TaggedWatcher(ITickCounter ticks) : TaggedWatcherBase<string>(ticks)
{
    protected override Result<int> Read(IMemoryReader reader)
    {
        return 7;
    }
}

file sealed class SourceWatcher(ITickCounter ticks)
    : Watcher<int>(ticks, new BufferMemory(Address.Zero, [], MemoryLayout.X64)), IWatcherSource
{
    public Watcher CreateWatcher(ITickCounter ticks)
    {
        throw new InvalidOperationException("CreateWatcher ran.");
    }

    protected override Result<int> Read(IMemoryReader reader)
    {
        return 1;
    }
}

file sealed class ThrowingSource : IWatcherSource
{
    public Watcher CreateWatcher(ITickCounter ticks)
    {
        throw new InvalidOperationException("The member isn't there.");
    }
}
