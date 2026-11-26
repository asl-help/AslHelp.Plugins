using AslHelp.Plugins.Members;
using AslHelp.Plugins.Tests.Sample;
using NUnit.Framework;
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

    // Boss is null when the chain gets built, so Count keeps both readings. A list later reads its number of items.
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

    // The engine can't check a typo on the null Boss at the script line, so the 1st read after Boss is there throws with it.
    [Test]
    public void Read_AMemberTheClassDoesntHave_ThrowsWithTheMember()
    {
        dynamic root = new MemberChain(_world.Path);
        MemberChain typo = root.Boss.Healht;
        _world.Members["Boss"] = new SampleObject("Boss", "Boss");

        Assert.That(() => _plugin!.Read(typo), Throws.InvalidOperationException.With.Message.EqualTo("Boss doesn't have a member Healht."));
    }

    private MemberChain BossCount()
    {
        dynamic root = new MemberChain(_world.Path);

        return root.Boss.Count;
    }
}
