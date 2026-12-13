using AslHelp.Engines;
using AslHelp.Memory;
using AslHelp.Plugins.Members;
using AslHelp.Plugins.Tests.Sample;
using NUnit.Framework;
using System;
using System.Collections.Generic;

namespace AslHelp.Plugins.Tests.Members;

public sealed class DynamicMembersTests
{
    // The binder of C# looks for a real member first, so Name is the name of the group and not an object of the world.
    [Test]
    public void Member_ARealMember_WinsOverGetMember()
    {
        var world = SampleObject.CreateWorld();
        world.Members["Name"] = new SampleObject("Name", "Label");
        dynamic group = new SampleGroup(world);

        object name = group.Name;
        object player = group.Player;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(name, Is.EqualTo("World"));
            Assert.That(player, Is.TypeOf<MemberChain>());
        }
    }

    // A group doesn't override GetItem, so an index fails with the text of the group.
    [Test]
    public void Index_WithoutItems_ThrowsNotIndexable()
    {
        dynamic group = new SampleGroup(SampleObject.CreateWorld());

        Assert.That(() => _ = group[0], Throws.InvalidOperationException.With.Message.EqualTo("World doesn't take an index."));
    }

    // A derived type can return the values of AslHelp.Engines as they are, so a script gets an IntPtr and a struct by members.
    [Test]
    public void Member_AnAddressAndAStruct_ConvertLikeTheValueOfAChain()
    {
        dynamic values = new ValueMembers(new Dictionary<string, object?>
        {
            ["Target"] = new Address(0x40),
            ["Position"] = new StructValue("Vector", ["X"], [2f]),
        });

        object target = values.Target;
        float x = values.Position.X;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(target, Is.EqualTo(new IntPtr(0x40)));
            Assert.That(x, Is.EqualTo(2f));
        }
    }
}

file sealed class ValueMembers(
    Dictionary<string, object?> members) : DynamicMembers
{
    protected override Result<object?> GetMember(string name)
    {
        return Result.Ok(members[name]);
    }
}
