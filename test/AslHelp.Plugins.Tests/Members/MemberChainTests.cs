using AslHelp.Engines;
using AslHelp.Memory;
using AslHelp.Memory.Watching;
using AslHelp.Plugins.Members;
using AslHelp.Plugins.Tests.Sample;
using Microsoft.CSharp.RuntimeBinder;
using NUnit.Framework;
using System;
using System.Collections.Generic;

namespace AslHelp.Plugins.Tests.Members;

public sealed class MemberChainTests
{
    private SampleObject _world = SampleObject.CreateWorld();

    [SetUp]
    public void SetUp()
    {
        _world = SampleObject.CreateWorld();
    }

    // Each member returns a new chain, so the text shows the path as the script wrote it.
    [Test]
    public void Member_AMemberOfTheObject_ReturnsALongerChain()
    {
        dynamic root = new MemberChain(_world.Path);

        object health = root.Player.Health;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(health, Is.TypeOf<MemberChain>());
            Assert.That(health.ToString(), Is.EqualTo("World.Player.Health"));
        }
    }

    // The path checks the step against the object that's there, so the script stops at the line with the reason of the path.
    [Test]
    public void Member_AMisspelledMember_ThrowsWithTheTextOfTheStep()
    {
        dynamic root = new MemberChain(_world.Path);

        Assert.That(() => _ = root.Player.Healt, Throws.InvalidOperationException.With.Message.EqualTo("Player doesn't have a member Healt."));
    }

    // Boss is null at init {}, so the step can't check it yet and the chain still works.
    [Test]
    public void Member_OnANullObject_ReturnsAChain()
    {
        dynamic root = new MemberChain(_world.Path);

        object health = root.Boss.Health;

        Assert.That(health.ToString(), Is.EqualTo("World.Boss.Health"));
    }

    // An int index and a string key both become a PathKey of the path.
    [Test]
    public void Index_AnIntAndAString_ReturnItemChains()
    {
        dynamic player = Player();

        object item = player.Items[1];
        object stat = player.Stats["two"];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(item.ToString(), Is.EqualTo("World.Player.Items[1]"));
            Assert.That(stat.ToString(), Is.EqualTo("World.Player.Stats[\"two\"]"));
        }
    }

    // A double isn't a key of any collection, so the message shows its type instead of a binder error.
    [Test]
    public void Index_AKeyThatIsntAnIntegerStringOrBool_ThrowsWithTheType()
    {
        dynamic player = Player();

        Assert.That(
            () => _ = player.Items[1.5],
            Throws.InvalidOperationException.With.Message.Contains("World.Player.Items").And.Message.Contains("Double"));
    }

    // A path item takes 1 key, so 2 indexes fail with the count.
    [Test]
    public void Index_2Indexes_Throws()
    {
        dynamic player = Player();

        Assert.That(() => _ = player.Items[1, 2], Throws.InvalidOperationException.With.Message.Contains("2"));
    }

    // Items is a list, so Count reads the number of items.
    [Test]
    public void Count_OnACollection_WatchesTheNumberOfItems()
    {
        dynamic player = Player();

        var watcher = CreateWatcher(player.Items.Count, new ManualTicks());

        Assert.That(watcher.Current, Is.EqualTo(2));
    }

    // An object with a member called Count gives the member and not a count.
    [Test]
    public void Count_AMemberCalledCount_WatchesTheMember()
    {
        ((SampleObject)_world.Members["Player"]!).Members["Count"] = 7;
        dynamic player = Player();

        var watcher = CreateWatcher(player.Count, new ManualTicks());

        Assert.That(watcher.Current, Is.EqualTo(7));
    }

    // Boss is null when the chain gets built, so both readings stay until a read works. A list then gives its count and an object its member.
    [Test]
    public void Count_OnAPathThatReadsLater_WatchesTheReadingThatFits()
    {
        dynamic root = new MemberChain(_world.Path);
        ManualTicks ticks = new();
        var listCount = CreateWatcher(root.Boss.Count, ticks);
        var memberCount = CreateWatcher(root.Boss.Count, ticks);
        object? before = listCount.Current;
        _ = memberCount.Current;

        _world.Members["Boss"] = new List<object?> { 1, 2, 3 };
        ticks.Value++;
        object? listValue = listCount.Current;
        SampleObject boss = new("Boss", "Boss");
        boss.Members["Count"] = 9;
        _world.Members["Boss"] = boss;
        ticks.Value++;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(before, Is.Null);
            Assert.That(listValue, Is.EqualTo(3));
            Assert.That(memberCount.Current, Is.EqualTo(9));
        }
    }

    // Health is a number, which has neither a member Count nor items, so the message comes from the member step.
    [Test]
    public void Count_NeitherAMemberNorACollection_ThrowsWithTheMemberText()
    {
        dynamic player = Player();

        Assert.That(() => _ = player.Health.Count, Throws.InvalidOperationException.With.Message.EqualTo("World.Player.Health doesn't take .Count."));
    }

    // A chain doesn't read on its own, so a script can't turn it into a value.
    [Test]
    public void Convert_ToAnInt_ThrowsABinderException()
    {
        dynamic health = Player().Health;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => (int)health, Throws.TypeOf<RuntimeBinderException>());
            Assert.That(
                () =>
                {
                    int value = health;
                    return value;
                },
                Throws.TypeOf<RuntimeBinderException>());
        }
    }

    // The chain implements the watcher source explicitly, so a game member called Path or CreateWatcher is a step.
    [Test]
    public void Member_CalledPathOrCreateWatcher_ReadsTheGameMember()
    {
        var player = (SampleObject)_world.Members["Player"]!;
        player.Members["Path"] = 1;
        player.Members["CreateWatcher"] = 2;
        dynamic chain = Player();

        object path = chain.Path;
        object createWatcher = chain.CreateWatcher;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(path.ToString(), Is.EqualTo("World.Player.Path"));
            Assert.That(createWatcher.ToString(), Is.EqualTo("World.Player.CreateWatcher"));
        }
    }

    // A script can't refer to Address, so an object reads as an IntPtr and a list of objects as an IntPtr array.
    [Test]
    public void CreateWatcher_AnObjectAddress_GivesAnIntPtr()
    {
        var player = (SampleObject)_world.Members["Player"]!;
        player.Members["Target"] = new Address(0x1234);
        Address[] addresses = [new(0x10), Address.Zero];
        IntPtr[] pointers = [new(0x10), IntPtr.Zero];
        player.Members["Targets"] = addresses;
        dynamic chain = Player();
        ManualTicks ticks = new();

        var target = CreateWatcher(chain.Target, ticks);
        var targets = CreateWatcher(chain.Targets, ticks);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(target.Current, Is.EqualTo(new IntPtr(0x1234)));
            Assert.That(targets.Current, Is.EqualTo(pointers));
        }
    }

    // Old keeps the members of the tick before, like old.pos.X of a script.
    [Test]
    public void CreateWatcher_AStruct_GivesMembersByNameInCurrentAndOld()
    {
        var player = (SampleObject)_world.Members["Player"]!;
        dynamic chain = Player();
        ManualTicks ticks = new();
        var watcher = CreateWatcher(chain.Position, ticks);
        dynamic first = watcher.Current!;
        bool changedFirst = watcher.Changed;

        player.Members["Position"] = new StructValue("Vector", ["X", "Y", "Z"], [5f, 2f, 3f]);
        ticks.Value++;
        dynamic current = watcher.Current!;
        dynamic old = watcher.Old!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That((float)first.X, Is.EqualTo(1f));
            Assert.That(changedFirst, Is.False);
            Assert.That((float)current.X, Is.EqualTo(5f));
            Assert.That((float)old.X, Is.EqualTo(1f));
            Assert.That(watcher.Changed, Is.True);
        }
    }

    // The path gives the same struct value while it doesn't change, so the chain doesn't wrap it again every tick.
    [Test]
    public void CreateWatcher_AnUnchangedStruct_KeepsTheSameWrapper()
    {
        dynamic chain = Player();
        ManualTicks ticks = new();
        var watcher = CreateWatcher(chain.Position, ticks);
        object? first = watcher.Current;

        ticks.Value++;

        Assert.That(watcher.Current, Is.SameAs(first));
    }

    // The registry check reads Watcher.Error, so the watcher of the chain gives the error of the path.
    [Test]
    public void CreateWatcher_AFailedRead_PassesTheErrorOn()
    {
        dynamic root = new MemberChain(_world.Path);
        ManualTicks ticks = new();
        var watcher = CreateWatcher(root.Boss.Health, ticks);
        object? current = watcher.Current;
        var throwing = CreateWatcher(root.Boss.Health, ticks);
        throwing.FailAction = FailAction.Throw;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(current, Is.Null);
            Assert.That(watcher.Error?.Message, Is.EqualTo("Can't read World.Boss.Health: World.Boss is null."));
            Assert.That(() => throwing.Current, Throws.InvalidOperationException.With.Message.Contains("World.Boss is null."));
        }
    }

    private static Watcher<object?> CreateWatcher(object chain, ITickCounter ticks)
    {
        return ((IWatcherSource<object?>)chain).CreateWatcher(ticks);
    }

    private dynamic Player()
    {
        dynamic root = new MemberChain(_world.Path);

        return root.Player;
    }
}

file sealed class ManualTicks : ITickCounter
{
    public long Value { get; set; }
}
