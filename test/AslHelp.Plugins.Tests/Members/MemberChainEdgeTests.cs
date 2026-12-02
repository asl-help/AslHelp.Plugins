using AslHelp.Engines;
using AslHelp.Memory.Watching;
using AslHelp.Plugins.Members;
using AslHelp.Plugins.Tests.Sample;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Dynamic;

namespace AslHelp.Plugins.Tests.Members;

public sealed class MemberChainEdgeTests
{
    private SampleObject _world = SampleObject.CreateWorld();

    [SetUp]
    public void SetUp()
    {
        _world = SampleObject.CreateWorld();
    }

    // A misspelled member fails every read with the same reason and doesn't change a chain next to it.
    [Test]
    public void Read_AMisspelledMemberTwice_FailsBothReadsAndLeavesOtherChainsAlone()
    {
        dynamic player = Player();
        var typo = (MemberChain)player.Healt;
        var health = (MemberChain)player.Health;

        string first = typo.Read().UnwrapErr().Message;
        string second = typo.Read().UnwrapErr().Message;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first, Is.EqualTo("Player doesn't have a member Healt."));
            Assert.That(second, Is.EqualTo(first));
            Assert.That(health.Read().Unwrap(), Is.EqualTo(100));
            Assert.That(health.Read<int>().Unwrap(), Is.EqualTo(100));
        }
    }

    // A member the game adds later fits the same chain on the next read, because a step doesn't check the game.
    [Test]
    public void Read_AMemberTheGameAddsLater_ReadsOnTheNextTry()
    {
        var mana = (MemberChain)Player().Mana;
        bool before = mana.Read().IsErr;

        ((SampleObject)_world.Members["Player"]!).Members["Mana"] = 30;

        Assert.That((before, mana.Read().Unwrap()), Is.EqualTo((true, (object)30)));
    }

    // An index past the end fails the read with the index.
    [TestCase(2L)]
    [TestCase(long.MaxValue)]
    public void Read_AnIndexPastTheEnd_FailsWithTheIndex(long index)
    {
        var item = (MemberChain)Player().Items[index];

        Assert.That(item.Read().UnwrapErr().Message, Is.EqualTo($"World.Player.Items doesn't have the item [{index}]."));
    }

    // A negative index is a key of the path like any other, so the engine decides that it doesn't fit.
    [Test]
    public void Read_ANegativeIndex_FailsWithTheIndex()
    {
        var item = (MemberChain)Player().Items[-1];

        Assert.That(item.Read().UnwrapErr().Message, Is.EqualTo("World.Player.Items doesn't have the item [-1]."));
    }

    // Count after a map reads the number of its entries, like after a list.
    [Test]
    public void Read_CountAfterAMap_ReadsTheNumberOfEntries()
    {
        var count = (MemberChain)Player().Stats.Count;

        Assert.That(count.Read<int>().Unwrap(), Is.EqualTo(1));
    }

    // A chain of 1000 steps through an object that refers to itself keeps every step and reads the value at the end.
    [Test]
    public void Read_AChainOf1000Steps_ReadsTheValueAtTheEnd()
    {
        _world.Members["Self"] = _world;
        dynamic chain = new MemberChain(_world.Path);
        for (int i = 0; i < 1000; i++)
        {
            chain = chain.Self;
        }

        var health = (MemberChain)chain.Player.Health;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(health.ToString(), Has.Length.EqualTo("World".Length + (1000 * ".Self".Length) + ".Player.Health".Length));
            Assert.That(health.Read<int>().Unwrap(), Is.EqualTo(100));
        }
    }

    // 2 watchers of 1 chain read on their own ticks and both follow a change of the game.
    [Test]
    public void CreateWatcher_TwiceFromOneChain_ReturnsTwoWatchersThatReadOnTheirOwn()
    {
        object health = Player().Health;
        Ticks firstTicks = new();
        Ticks secondTicks = new();
        var first = ((IWatcherSource)health).CreateWatcher(firstTicks);
        var second = ((IWatcherSource)health).CreateWatcher(secondTicks);
        _ = first.Current;
        _ = second.Current;

        ((SampleObject)_world.Members["Player"]!).Members["Health"] = 50;
        firstTicks.Value++;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first.Current, Is.EqualTo(50));
            Assert.That(second.Current, Is.EqualTo(100));
            Assert.That(first, Is.Not.SameAs(second));
        }
    }

    // Every tick of a watcher of a misspelled member fails, also for a watcher of the same chain made later.
    [Test]
    public void CreateWatcher_AMisspelledMember_FailsOnEveryTickForEveryWatcher()
    {
        object typo = Player().Healt;
        Ticks ticks = new();
        var watcher = ((IWatcherSource)typo).CreateWatcher(ticks);
        List<string?> errors = [];

        for (int i = 0; i < 3; i++)
        {
            _ = watcher.Current;
            errors.Add(watcher.Error?.Message);
            ticks.Value++;
        }

        var later = ((IWatcherSource)typo).CreateWatcher(ticks);
        _ = later.Current;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(errors, Is.All.EqualTo("Player doesn't have a member Healt."));
            Assert.That(later.Error?.Message, Is.EqualTo("Player doesn't have a member Healt."));
        }
    }

    // A binder can pass any text as a member name, so an empty name, a dot or a name outside of ASCII becomes a step that fails the read.
    [TestCase("")]
    [TestCase("Player.Health")]
    [TestCase("名前")]
    [TestCase(" ")]
    public void TryGetMember_AnOddMemberName_ReturnsAChainThatFailsTheRead(string name)
    {
        MemberChain root = new(_world.Path);

        bool found = root.TryGetMember(new NameBinder(name), out object? result);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(found, Is.True);
            Assert.That(result?.ToString(), Is.EqualTo("World." + name));
            Assert.That(((MemberChain)result!).Read().UnwrapErr().Message, Is.EqualTo($"World doesn't have a member {name}."));
        }
    }

    private dynamic Player()
    {
        dynamic root = new MemberChain(_world.Path);

        return root.Player;
    }
}

file sealed class Ticks : ITickCounter
{
    public long Value { get; set; }
}

file sealed class NameBinder(
    string name) : GetMemberBinder(name, ignoreCase: false)
{
    public override DynamicMetaObject FallbackGetMember(DynamicMetaObject target, DynamicMetaObject? errorSuggestion)
    {
        throw new NotSupportedException();
    }
}
