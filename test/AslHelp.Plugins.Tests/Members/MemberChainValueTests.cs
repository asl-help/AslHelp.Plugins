using AslHelp.Engines;
using AslHelp.Memory;
using AslHelp.Memory.Watching;
using AslHelp.Plugins.Members;
using AslHelp.Plugins.Tests.Sample;
using AslHelp.Plugins.Watching;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;

namespace AslHelp.Plugins.Tests.Members;

// The plugin watcher of a chain converts the value for the script, so the conversion tests watch through the plugin.
public sealed class MemberChainValueTests
{
    private Process? _game;
    private SampleObject _player = new("Player", "Player");
    private FakePlugin? _plugin;
    private ManualTicks _ticks = new();
    private SampleObject _world = SampleObject.CreateWorld();

    [SetUp]
    public void SetUp()
    {
        _world = SampleObject.CreateWorld();
        _player = (SampleObject)_world.Members["Player"]!;
        _ticks = new();
        _game = Process.GetCurrentProcess();
        _plugin = new(new FakeScriptHost { Game = _game });
        _plugin.Initialize();
    }

    [TearDown]
    public void TearDown()
    {
        _plugin?.Shutdown();
        _game?.Dispose();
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

    // A script can't refer to Address, so an object reads as an IntPtr and a list of objects as an IntPtr array.
    [Test]
    public void Watch_AnObjectAddress_GivesAnIntPtr()
    {
        _player.Members["Target"] = new Address(0x1234);
        Address[] addresses = [new(0x10), Address.Zero];
        IntPtr[] pointers = [new(0x10), IntPtr.Zero];
        _player.Members["Targets"] = addresses;
        dynamic chain = Player();

        var target = Watch(chain.Target);
        var targets = Watch(chain.Targets);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(target.Current, Is.EqualTo(new IntPtr(0x1234)));
            Assert.That(targets.Current, Is.EqualTo(pointers));
        }
    }

    // Old keeps the members of the update before, like old.pos.X of a script.
    [Test]
    public void Watch_AStruct_GivesMembersByNameInCurrentAndOld()
    {
        var watcher = Watch(Player().Position);
        dynamic first = watcher.Current;
        bool changedFirst = watcher.Changed;

        _player.Members["Position"] = new StructValue("Vector", ["X", "Y", "Z"], [5f, 2f, 3f]);
        _ = watcher.Update(_game!);
        dynamic current = watcher.Current;
        dynamic old = watcher.Old;

        using (Assert.EnterMultipleScope())
        {
            Assert.That((float)first.X, Is.EqualTo(1f));
            Assert.That(changedFirst, Is.False);
            Assert.That((float)current.X, Is.EqualTo(5f));
            Assert.That((float)old.X, Is.EqualTo(1f));
            Assert.That(watcher.Changed, Is.True);
        }
    }

    // The path gives the same struct value while it doesn't change, so the watcher doesn't wrap it again on each update.
    [Test]
    public void Watch_AnUnchangedStruct_KeepsTheSameWrapper()
    {
        var watcher = Watch(Player().Position);
        object first = watcher.Current;

        _ = watcher.Update(_game!);

        Assert.That(watcher.Current, Is.SameAs(first));
    }

    // A path can give a new box of the same address, so the IntPtr compares by value and the watcher doesn't report a change.
    [Test]
    public void Watch_ANewBoxOfTheSameAddress_DoesntReportAChange()
    {
        _player.Members["Target"] = new Address(0x1234);
        var watcher = Watch(Player().Target);

        _player.Members["Target"] = new Address(0x1234);
        _ = watcher.Update(_game!);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(watcher.Current, Is.EqualTo(new IntPtr(0x1234)));
            Assert.That(watcher.Changed, Is.False);
        }
    }

    // A new struct value with the same members equals the old one, so the watcher keeps the wrapper and doesn't allocate a new one.
    [Test]
    public void Watch_AnEqualStructInANewInstance_KeepsTheWrapper()
    {
        var watcher = Watch(Player().Position);
        object first = watcher.Current;

        _player.Members["Position"] = new StructValue("Vector", ["X", "Y", "Z"], [1f, 2f, 3f]);
        _ = watcher.Update(_game!);
        object second = watcher.Current;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(second, Is.SameAs(first));
            Assert.That(watcher.Changed, Is.False);
        }
    }

    // A script can't use a type of AslHelp.Engines or AslHelp.Memory, so the items of a set, a map and a struct array convert too.
    [Test]
    public void Watch_ASetAMapAndAStructArrayOfEngineValues_ConvertTheirItems()
    {
        _player.Members["Targets"] = new HashSet<Address> { new(0x10), new(0x20) };
        _player.Members["Owners"] = new Dictionary<string, Address> { ["boss"] = new(0x30) };
        _player.Members["Path"] = (StructValue[])[new("Vector", ["X"], [4f])];
        dynamic chain = Player();

        var targets = Watch(chain.Targets);
        var owners = Watch(chain.Owners);
        var path = Watch(chain.Path);
        dynamic points = path.Current;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                targets.Current,
                Is.TypeOf<HashSet<IntPtr>>().And.Count.EqualTo(2).And.Contains(new IntPtr(0x10)).And.Contains(new IntPtr(0x20)));
            Assert.That(owners.Current, Is.EqualTo(new Dictionary<object, object?> { ["boss"] = new IntPtr(0x30) }));
            Assert.That((float)points[0].X, Is.EqualTo(4f));
        }
    }

    // A map keyed by objects reaches a script with IntPtr keys.
    [Test]
    public void Watch_AMapWithAddressKeys_GivesIntPtrKeys()
    {
        _player.Members["Scores"] = new Dictionary<Address, int> { [new(0x10)] = 3 };

        var watcher = Watch(Player().Scores);

        Assert.That(watcher.Current, Is.EqualTo(new Dictionary<object, object?> { [new IntPtr(0x10)] = 3 }));
    }

    // Keys and values both convert when both are objects.
    [Test]
    public void Watch_AMapWithAddressKeysAndValues_ConvertsBoth()
    {
        _player.Members["Links"] = new Dictionary<Address, Address> { [new(0x10)] = new(0x20) };

        var watcher = Watch(Player().Links);

        Assert.That(watcher.Current, Is.EqualTo(new Dictionary<object, object?> { [new IntPtr(0x10)] = new IntPtr(0x20) }));
    }

    // A struct value in a map gets its members by name, like a struct value of a member.
    [Test]
    public void Watch_AMapWithStructValues_GivesStructMembers()
    {
        _player.Members["Spawns"] = new Dictionary<string, StructValue> { ["start"] = new("Vector", ["X"], [4f]) };

        var watcher = Watch(Player().Spawns);
        dynamic spawns = watcher.Current;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(watcher.Current, Is.TypeOf<Dictionary<object, object?>>());
            Assert.That((float)spawns["start"].X, Is.EqualTo(4f));
        }
    }

    // A set of struct values becomes a set of their members.
    [Test]
    public void Watch_ASetOfStructValues_GivesStructMembers()
    {
        _player.Members["Points"] = new HashSet<StructValue> { new("Vector", ["X"], [4f]) };

        var watcher = Watch(Player().Points);

        Assert.That(watcher.Current, Is.TypeOf<HashSet<StructMembers>>().And.Count.EqualTo(1));
    }

    // A map without objects or structs doesn't need a conversion, so the script gets the instance of the path.
    [Test]
    public void CreateWatcher_AMapOfNumbers_KeepsTheInstance()
    {
        Dictionary<string, int> stats = new() { ["one"] = 1 };
        _player.Members["Numbers"] = stats;

        var watcher = CreateWatcher(Player().Numbers);

        Assert.That(watcher.Current, Is.SameAs(stats));
    }

    // An empty list of objects becomes an empty IntPtr array and a null object inside a struct stays null.
    [Test]
    public void Watch_AnEmptyAddressArrayAndANullStructMember_ConvertAsTheyAre()
    {
        _player.Members["Targets"] = (Address[])[];
        _player.Members["Link"] = new StructValue("Link", ["Owner", "Targets"], [null, (Address[])[new(0x20)]]);
        dynamic chain = Player();

        var targets = Watch(chain.Targets);
        var link = Watch(chain.Link);
        dynamic current = link.Current;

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

    // The text of the watcher is the path, so a log line of a watcher without a name shows which chain failed.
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

    private PluginWatcher Watch(object chain)
    {
        var watcher = _plugin!.Watch((IWatcherSource)chain);
        _ = watcher.Update(_game!);

        return watcher;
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
