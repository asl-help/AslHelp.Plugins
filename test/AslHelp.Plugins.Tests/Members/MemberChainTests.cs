using AslHelp.Engines;
using AslHelp.Engines.Errors;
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

    // The member Count doesn't fit, but the number of items fails for another reason, so the watcher and Read give that reason.
    [Test]
    public void Count_AMemberThatDoesntFitAndACountThatDoesntReadYet_GivesTheCountError()
    {
        FixedError memberError = new(true, "Boss doesn't have a member Count.");
        FixedError countError = new(false, "Can't read the items of World.Boss.");
        dynamic root = new MemberChain(new FixedPath(new FixedPath(memberError), new FixedPath(countError)));
        object count = root.Count;

        var watcher = CreateWatcher(count, new ManualTicks());
        _ = watcher.Current;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(watcher.Error, Is.SameAs(countError));
            Assert.That(((MemberChain)count).Read().UnwrapErr(), Is.SameAs(countError));
        }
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

    // The plugin watcher logs Watcher.Error, so the watcher of the chain gives the error of the path.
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

// An unchecked path with 1 fixed result, whose member Count and number of items are the paths it gets.
file sealed class FixedPath(
    Result<object?> result,
    IMemberPath? member = null,
    IMemberPath? count = null) : IMemberPath
{
    public FixedPath(IMemberPath member, IMemberPath count)
        : this(Result.Ok<object?>(null), member, count)
    {
    }

    public FixedPath(ResultError error)
        : this((Result<object?>)error)
    {
    }

    public bool IsChecked => false;

    public Result<IMemberPath> Count()
    {
        return Result.Ok(count!);
    }

    public Watcher<object?> CreateWatcher(ITickCounter ticks)
    {
        return new FixedWatcher(ticks, result);
    }

    Watcher IWatcherSource.CreateWatcher(ITickCounter ticks)
    {
        return CreateWatcher(ticks);
    }

    public Result<IMemberPath> Item(PathKey key)
    {
        throw new NotSupportedException();
    }

    public Result<IMemberPath> Member(string name)
    {
        return Result.Ok(member!);
    }

    public Result<object?> Read()
    {
        return result;
    }

    public Result<T> Read<T>()
    {
        throw new NotSupportedException();
    }

    public Result<IWatcherSource<T>> Value<T>()
    {
        throw new NotSupportedException();
    }
}

file sealed class FixedWatcher(
    ITickCounter ticks,
    Result<object?> result) : Watcher<object?>(ticks)
{
    protected override Result<object?> Read()
    {
        return result;
    }
}

file sealed record FixedError(
    bool IsShape,
    string Text) : MemberPathError
{
    public override bool IsShapeMismatch => IsShape;

    public override string Message => Text;
}
