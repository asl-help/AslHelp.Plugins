using AslHelp.Engines;
using AslHelp.Memory;
using AslHelp.Memory.Watching;
using AslHelp.Plugins.Members;
using AslHelp.Plugins.Tests.Sample;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

namespace AslHelp.Plugins.Tests.Members;

public sealed class MemberChainValueTests
{
    private SampleObject _player = new("Player", "Player");
    private ManualTicks _ticks = new();
    private SampleObject _world = SampleObject.CreateWorld();

    [SetUp]
    public void SetUp()
    {
        _world = SampleObject.CreateWorld();
        _player = (SampleObject)_world.Members["Player"]!;
        _ticks = new();
    }

    // An empty list and a map both count their items, so a script can wait for the 1st item.
    [Test]
    public void Count_AnEmptyListAndAMap_WatchTheirItems()
    {
        _player.Members["Items"] = new List<object?>();
        _player.Members["Stats"] = new Dictionary<string, object?> { ["one"] = 1, ["two"] = 2, ["three"] = 3 };
        dynamic chain = Player();

        var items = CreateWatcher(chain.Items.Count);
        var stats = CreateWatcher(chain.Stats.Count);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(items.Current, Is.EqualTo(0));
            Assert.That(stats.Current, Is.EqualTo(3));
        }
    }

    // Boss turns into an object without a member Count, so neither reading works and the watcher gives the error of the member step.
    [Test]
    public void Count_OnAPathThatReadsLaterAsAnObjectWithoutCount_GivesTheMemberError()
    {
        dynamic root = new MemberChain(_world.Path);
        var watcher = CreateWatcher(root.Boss.Count);
        _ = watcher.Current;

        _world.Members["Boss"] = new SampleObject("Boss", "Boss");
        _ticks.Value++;
        object? current = watcher.Current;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(current, Is.Null);
            Assert.That(watcher.Error?.Message, Is.EqualTo("Boss doesn't have a member Count."));
        }
    }

    // The watcher keeps the 1st reading that works, so a list that later turns into an object fails instead of reading its member.
    [Test]
    public void Count_AfterTheCountReadingWorked_KeepsIt()
    {
        dynamic root = new MemberChain(_world.Path);
        var watcher = CreateWatcher(root.Boss.Count);
        _world.Members["Boss"] = new List<object?> { 1, 2 };
        object? listCount = watcher.Current;

        SampleObject boss = new("Boss", "Boss");
        boss.Members["Count"] = 9;
        _world.Members["Boss"] = boss;
        _ticks.Value++;
        object? afterChange = watcher.Current;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(listCount, Is.EqualTo(2));
            Assert.That(afterChange, Is.Null);
            Assert.That(watcher.Error?.Message, Is.EqualTo("World.Boss doesn't take .Count."));
        }
    }

    // A path can give a new box of the same address, so the IntPtr compares by value and the watcher doesn't report a change.
    [Test]
    public void CreateWatcher_ANewBoxOfTheSameAddress_DoesntReportAChange()
    {
        _player.Members["Target"] = new Address(0x1234);
        var watcher = CreateWatcher(Player().Target);
        _ = watcher.Current;

        _player.Members["Target"] = new Address(0x1234);
        _ticks.Value++;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(watcher.Current, Is.EqualTo(new IntPtr(0x1234)));
            Assert.That(watcher.Changed, Is.False);
        }
    }

    // A new struct value with the same members equals the old one, so the watcher keeps the wrapper and doesn't allocate a new one.
    [Test]
    public void CreateWatcher_AnEqualStructInANewInstance_KeepsTheWrapper()
    {
        var watcher = CreateWatcher(Player().Position);
        object? first = watcher.Current;

        _player.Members["Position"] = new StructValue("Vector", ["X", "Y", "Z"], [1f, 2f, 3f]);
        _ticks.Value++;
        object? second = watcher.Current;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(second, Is.SameAs(first));
            Assert.That(watcher.Changed, Is.False);
        }
    }

    // A script can't use a type of AslHelp.Engines or AslHelp.Memory, so the items of a set, a map and a struct array convert too.
    [Test]
    public void CreateWatcher_ASetAMapAndAStructArrayOfEngineValues_ConvertTheirItems()
    {
        _player.Members["Targets"] = new HashSet<Address> { new(0x10), new(0x20) };
        _player.Members["Owners"] = new Dictionary<string, Address> { ["boss"] = new(0x30) };
        _player.Members["Path"] = (StructValue[])[new("Vector", ["X"], [4f])];
        dynamic chain = Player();

        var targets = CreateWatcher(chain.Targets);
        var owners = CreateWatcher(chain.Owners);
        var path = CreateWatcher(chain.Path);
        dynamic points = path.Current!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                targets.Current,
                Is.TypeOf<HashSet<IntPtr>>().And.Count.EqualTo(2).And.Contains(new IntPtr(0x10)).And.Contains(new IntPtr(0x20)));
            Assert.That(owners.Current, Is.EqualTo(new Dictionary<string, IntPtr> { ["boss"] = new(0x30) }));
            Assert.That((float)points[0].X, Is.EqualTo(4f));
        }
    }

    // An empty list of objects becomes an empty IntPtr array and a null object inside a struct stays null.
    [Test]
    public void CreateWatcher_AnEmptyAddressArrayAndANullStructMember_ConvertAsTheyAre()
    {
        _player.Members["Targets"] = (Address[])[];
        _player.Members["Link"] = new StructValue("Link", ["Owner", "Targets"], [null, (Address[])[new(0x20)]]);
        dynamic chain = Player();

        var targets = CreateWatcher(chain.Targets);
        var link = CreateWatcher(chain.Link);
        dynamic current = link.Current!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(targets.Current, Is.EqualTo((IntPtr[])[]));
            Assert.That((object?)current.Owner, Is.Null);
            Assert.That((IntPtr[])current.Targets, Is.EqualTo((IntPtr[])[new(0x20)]));
        }
    }

    // A number, a bool and a string go to the script as they are.
    [Test]
    public void CreateWatcher_ANumberABoolAndAString_GivesThemAsTheyAre()
    {
        _player.Members["Alive"] = true;
        _player.Members["Title"] = "Spieler 日本";
        dynamic chain = Player();

        var health = CreateWatcher(chain.Health);
        var alive = CreateWatcher(chain.Alive);
        var title = CreateWatcher(chain.Title);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(health.Current, Is.TypeOf<int>().And.EqualTo(100));
            Assert.That(alive.Current, Is.TypeOf<bool>().And.EqualTo(true));
            Assert.That(title.Current, Is.EqualTo("Spieler 日本"));
        }
    }

    // LiveSplit runs with the culture of the user, so vars.Log(current.pos) still writes 1.5 and not 1,5.
    [Test]
    public void CreateWatcher_AStructUnderAGermanCulture_WritesInvariantNumbers()
    {
        _player.Members["Position"] = new StructValue("Vector", ["X", "Y", "Z"], [1.5f, 2f, 3f]);
        var watcher = CreateWatcher(Player().Position);
        var culture = Thread.CurrentThread.CurrentCulture;

        string? text;
        try
        {
            Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
            text = watcher.Current?.ToString();
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = culture;
        }

        Assert.That(text, Is.EqualTo("Vector(X: 1.5, Y: 2, Z: 3)"));
    }

    // Player goes away and comes back, so the watcher reports the error in between and reads the value again after.
    [Test]
    public void CreateWatcher_AnObjectThatGoesAwayAndComesBack_ReadsAgain()
    {
        var watcher = CreateWatcher(Player().Health);
        object? before = watcher.Current;

        _world.Members["Player"] = null;
        _ticks.Value++;
        object? gone = watcher.Current;
        string? error = watcher.Error?.Message;

        _world.Members["Player"] = _player;
        _player.Members["Health"] = 50;
        _ticks.Value++;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(before, Is.EqualTo(100));
            Assert.That(gone, Is.Null);
            Assert.That(error, Is.EqualTo("Can't read World.Player.Health: World.Player is null."));
            Assert.That(watcher.Current, Is.EqualTo(50));
            Assert.That(watcher.Error, Is.Null);
        }
    }

    // 2 watchers of 1 chain read on their own, so a script can register the same chain twice.
    [Test]
    public void CreateWatcher_TwiceOn1Chain_GivesWatchersThatDontShareState()
    {
        object chain = Player().Health;
        var first = CreateWatcher(chain);
        _ = first.Current;

        _player.Members["Health"] = 7;
        _ticks.Value++;
        var second = CreateWatcher(chain);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(second.Current, Is.EqualTo(7));
            Assert.That(second.Changed, Is.False);
            Assert.That(first.Old, Is.EqualTo(100));
            Assert.That(first.Changed, Is.True);
        }
    }

    // The text of the watcher is the path, so a log line of the registry shows which chain failed.
    [Test]
    public void ToString_OfTheWatcher_ReturnsThePath()
    {
        var watcher = CreateWatcher(Player().Stats["two"]);

        Assert.That(watcher.ToString(), Is.EqualTo("World.Player.Stats[\"two\"]"));
    }

    private Watcher<object?> CreateWatcher(object chain)
    {
        return ((IWatcherSource<object?>)chain).CreateWatcher(_ticks);
    }

    private dynamic Player()
    {
        dynamic root = new MemberChain(_world.Path);

        return root.Player;
    }

    private sealed class ManualTicks : ITickCounter
    {
        public long Value { get; set; }
    }
}
