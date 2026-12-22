using AslHelp.Plugins.Members;
using AslHelp.Plugins.Tests.Sample;
using Microsoft.CSharp.RuntimeBinder;
using NUnit.Framework;
using System;
using System.Collections.Generic;

namespace AslHelp.Plugins.Tests.Members;

public sealed class MemberChainKeyTests
{
    private SampleObject _world = SampleObject.CreateWorld();

    [SetUp]
    public void SetUp()
    {
        _world = SampleObject.CreateWorld();
    }

    // A script can write the index with any integer type, like a byte of a settings value. Each one becomes the same key.
    [TestCase((byte)1)]
    [TestCase((sbyte)1)]
    [TestCase((short)1)]
    [TestCase((ushort)1)]
    [TestCase(1u)]
    [TestCase(1L)]
    [TestCase(1UL)]
    public void Index_AnyIntegerType_ReturnsTheSameItemChain(object index)
    {
        dynamic items = Player().Items;

        object item = items[(dynamic)index];

        Assert.That(item.ToString(), Is.EqualTo("World.Player.Items[1]"));
    }

    // A key past long.MaxValue stays the number the script wrote, so the read fails with that number and not with an overflow.
    [Test]
    public void Index_AUlongPastLongMaxValue_FailsTheReadWithTheNumber()
    {
        dynamic items = Player().Items;
        object item = items[ulong.MaxValue];

        Assert.That(((MemberChain)item).Read().UnwrapErr().Message, Is.EqualTo("World.Player.Items doesn't take [18446744073709551615]."));
    }

    // A null key doesn't have a type, so the message shows null.
    [Test]
    public void Index_ANullKey_ThrowsWithNull()
    {
        dynamic stats = Player().Stats;

        Assert.That(
            () => _ = stats[(string?)null],
            Throws.InvalidOperationException.With.Message.EqualTo(
                "World.Player.Stats can't take a key of type null. Use an integer, a string or a bool."));
    }

    // 'a' is a char in C#, which an author can write by mistake for "a".
    [Test]
    public void Index_ACharKey_ThrowsWithTheType()
    {
        dynamic stats = Player().Stats;

        Assert.That(
            () => _ = stats['a'],
            Throws.InvalidOperationException.With.Message.EqualTo(
                "World.Player.Stats can't take a key of type Char. Use an integer, a string or a bool."));
    }

    // A script gets an object as an IntPtr, which isn't a key, so the message shows its type.
    [Test]
    public void Index_AnIntPtrKey_ThrowsWithTheType()
    {
        dynamic stats = Player().Stats;

        Assert.That(() => _ = stats[new IntPtr(0x10)], Throws.InvalidOperationException.With.Message.Contains("of type IntPtr."));
    }

    // A bool is a key of the path, so the step gets it and the read fails with the text of the path.
    [Test]
    public void Index_ABoolKey_PassesItToThePath()
    {
        dynamic stats = Player().Stats;
        object stat = stats[true];

        Assert.That(((MemberChain)stat).Read().UnwrapErr().Message, Is.EqualTo("World.Player.Stats doesn't take [true]."));
    }

    // The text escapes " and \ of a key, so the path shows 1 key per pair of brackets, also with other letters.
    [Test]
    public void Index_AStringKeyWithQuotesBackslashesAndUnicode_EscapesTheText()
    {
        dynamic stats = Player().Stats;

        object stat = stats["a\"b\\ü 日本"];
        object empty = stats[""];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(stat.ToString(), Is.EqualTo("World.Player.Stats[\"a\\\"b\\\\ü 日本\"]"));
            Assert.That(empty.ToString(), Is.EqualTo("World.Player.Stats[\"\"]"));
        }
    }

    // An item of an item is 1 more step, so a script reads a nested collection like items[1][0].
    [Test]
    public void Index_AnItemOfAnItem_ReturnsALongerChain()
    {
        var player = (SampleObject)_world.Members["Player"]!;
        player.Members["Grid"] = new List<object?> { new List<object?> { 1 }, new List<object?> { 2, 3 } };
        dynamic chain = Player();

        object cell = chain.Grid[1][0];

        Assert.That(cell.ToString(), Is.EqualTo("World.Player.Grid[1][0]"));
    }

    // A member with letters outside ASCII is a C# name too, so the step looks it up as the script wrote it.
    [Test]
    public void Member_AUnicodeName_ReturnsALongerChain()
    {
        var player = (SampleObject)_world.Members["Player"]!;
        player.Members["Größe_日本"] = 1;
        dynamic chain = Player();

        object size = chain.Größe_日本;

        Assert.That(size.ToString(), Is.EqualTo("World.Player.Größe_日本"));
    }

    // A chain passes each member to the engine as the script wrote it. A member or Count in another case fails the read.
    [Test]
    public void Member_AnotherCase_FailsTheRead()
    {
        dynamic chain = Player();

        object health = chain.health;
        object x = chain.Position.x;
        object count = chain.Items.count;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(((MemberChain)health).Read().UnwrapErr().Message, Is.EqualTo("Player doesn't have a member health."));
            Assert.That(((MemberChain)x).Read().UnwrapErr().Message, Is.EqualTo("Vector doesn't have a member x."));
            Assert.That(((MemberChain)count).Read().UnwrapErr().Message, Is.EqualTo("World.Player.Items doesn't take .count."));
        }
    }

    // A struct in the middle is a step too, so a script can watch 1 member of it. A member the struct doesn't have fails the read.
    [Test]
    public void Member_OfAStructInTheMiddle_ReturnsAChainThatReadsTheMember()
    {
        dynamic chain = Player();

        object x = chain.Position.X;
        object w = chain.Position.W;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(x.ToString(), Is.EqualTo("World.Player.Position.X"));
            Assert.That(((MemberChain)x).Read().Unwrap(), Is.EqualTo(1f));
            Assert.That(((MemberChain)w).Read().UnwrapErr().Message, Is.EqualTo("Vector doesn't have a member W."));
        }
    }

    // A chain doesn't take a value, so an assignment fails in the binder instead of writing game memory.
    [Test]
    public void SetMember_OnAChain_ThrowsABinderException()
    {
        dynamic chain = Player();

        Assert.That(() => chain.Health = 5, Throws.TypeOf<RuntimeBinderException>());
    }

    private dynamic Player()
    {
        dynamic root = new MemberChain(_world.Path);

        return root.Player;
    }
}
