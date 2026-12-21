using AslHelp.Memory;
using AslHelp.Plugins.Members;
using AslHelp.Plugins.Tests.Sample;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace AslHelp.Plugins.Tests;

public sealed class PluginBaseReadTests
{
    private Process? _game;
    private FakePlugin? _plugin;
    private SampleObject _world = SampleObject.CreateWorld();

    [SetUp]
    public void SetUp()
    {
        _world = SampleObject.CreateWorld();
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

    // Boss is null when the chain gets built and a list later reads its number of items.
    [Test]
    public void Read_ACountOnAListThatCameLater_ReadsTheNumberOfItems()
    {
        var count = BossCount();

        _world.Members["Boss"] = new List<object?> { 1, 2, 3 };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_plugin!.Read(count), Is.EqualTo(3));
            Assert.That(_plugin.Read<int>(count), Is.EqualTo(3));
        }
    }

    // The member Count is there and only the type is wrong, so the message is the one of the member and not of the number of items.
    [Test]
    public void Read_ACountMemberOfAnotherType_ThrowsWithTheTypeOfTheMember()
    {
        var count = BossCount();
        SampleObject boss = new("Boss", "Boss");
        boss.Members["Count"] = 9;
        _world.Members["Boss"] = boss;

        Assert.That(() => _plugin!.Read<string>(count), Throws.InvalidOperationException.With.Message.EqualTo("World.Boss.Count isn't a String."));
    }

    // A step doesn't read the game, so the 1st read after Boss is there throws with the typo.
    [Test]
    public void Read_AMemberTheClassDoesntHave_ThrowsWithTheMember()
    {
        dynamic root = new MemberChain(_world.Path);
        MemberChain typo = root.Boss.Healht;
        _world.Members["Boss"] = new SampleObject("Boss", "Boss");

        Assert.That(() => _plugin!.Read(typo), Throws.InvalidOperationException.With.Message.EqualTo("Boss doesn't have a member Healht."));
    }

    // The member the class doesn't have fails the read, so both forms return false instead of throwing.
    [Test]
    public void TryRead_AMisspelledMember_ReturnsFalse()
    {
        dynamic root = new MemberChain(_world.Path);
        MemberChain typo = root.Boss.Healht;
        _world.Members["Boss"] = new SampleObject("Boss", "Boss");

        bool read = _plugin!.TryRead(out object? value, typo);
        bool readTyped = _plugin.TryRead(out int typed, typo);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(read, Is.False);
            Assert.That(value, Is.Null);
            Assert.That(readTyped, Is.False);
            Assert.That(typed, Is.Zero);
        }
    }

    // A chain that reads returns the value of Read, with a struct as its members by name.
    [Test]
    public void TryRead_AChainThatReads_ReturnsTheValueOfRead()
    {
        dynamic root = new MemberChain(_world.Path);
        MemberChain health = root.Player.Health;
        MemberChain position = root.Player.Position;

        bool readHealth = _plugin!.TryRead(out object? value, health);
        bool readTyped = _plugin.TryRead(out int typed, health);
        bool readPosition = _plugin.TryRead(out object? members, position);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(readHealth, Is.True);
            Assert.That(value, Is.EqualTo(_plugin.Read(health)));
            Assert.That(readTyped, Is.True);
            Assert.That(typed, Is.EqualTo(100));
            Assert.That(readPosition, Is.True);
            Assert.That(((dynamic)members!).Y, Is.EqualTo(2f));
        }
    }

    // Health reads as an int, so a string read of it returns false and leaves the string null.
    [Test]
    public void TryRead_AnotherTypeThanTheValue_ReturnsFalse()
    {
        dynamic root = new MemberChain(_world.Path);
        MemberChain health = root.Player.Health;

        bool read = _plugin!.TryRead(out string? text, health);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(read, Is.False);
            Assert.That(text, Is.Null);
        }
    }

    // Boss is null in the world, so the chain through it doesn't read.
    [Test]
    public void TryRead_ANullObjectOnTheWay_ReturnsFalse()
    {
        dynamic root = new MemberChain(_world.Path);
        MemberChain health = root.Boss.Health;

        Assert.That(_plugin!.TryRead(out object? _, health), Is.False);
    }

    // A call before Initialize still throws like Read, because it's a mistake of the script and not a chain that doesn't read.
    [Test]
    public void TryRead_BeforeInitialize_ThrowsWithInitialize()
    {
        FakePlugin plugin = new(new FakeScriptHost());
        dynamic root = new MemberChain(_world.Path);
        MemberChain health = root.Player.Health;

        Assert.That(() => plugin.TryRead(out object? _, health), Throws.InvalidOperationException.With.Message.Contains("Initialize"));
    }

    // A call after Shutdown still throws like Read, because the plugin doesn't read for a script that stopped.
    [Test]
    public void TryRead_AfterShutdown_ThrowsWithShutdown()
    {
        dynamic root = new MemberChain(_world.Path);
        MemberChain health = root.Player.Health;

        _plugin!.Shutdown();

        Assert.That(() => _plugin.TryRead(out int _, health), Throws.InvalidOperationException.With.Message.EqualTo(SR.ShutDown));
    }

    // A failed try doesn't keep the chain from reading, so the same chain reads once Boss is there.
    [Test]
    public void TryRead_AfterAFailedTryOnceTheObjectIsThere_ReturnsTrue()
    {
        dynamic root = new MemberChain(_world.Path);
        MemberChain health = root.Boss.Health;
        bool before = _plugin!.TryRead(out int _, health);

        SampleObject boss = new("Boss", "Boss");
        boss.Members["Health"] = 500;
        _world.Members["Boss"] = boss;
        bool after = _plugin.TryRead(out int value, health);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(before, Is.False);
            Assert.That(after, Is.True);
            Assert.That(value, Is.EqualTo(500));
        }
    }

    // An object address converts like in Read, so a script gets an IntPtr and not an Address it can't use.
    [Test]
    public void TryRead_AnAddressMember_ReturnsAnIntPtr()
    {
        _world.Members["Target"] = new Address(0x1234);
        dynamic root = new MemberChain(_world.Path);
        MemberChain target = root.Target;

        bool read = _plugin!.TryRead(out object? value, target);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(read, Is.True);
            Assert.That(value, Is.EqualTo(new IntPtr(0x1234)));
        }
    }

    private MemberChain BossCount()
    {
        dynamic root = new MemberChain(_world.Path);

        return root.Boss.Count;
    }
}
