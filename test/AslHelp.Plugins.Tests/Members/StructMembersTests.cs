using AslHelp.Engines;
using AslHelp.Memory;
using AslHelp.Plugins.Members;
using NUnit.Framework;
using System;

namespace AslHelp.Plugins.Tests.Members;

public sealed class StructMembersTests
{
    // A script reads a member of a struct value by its name, like current.pos.X.
    [Test]
    public void Member_ByName_ReturnsTheValue()
    {
        dynamic position = new StructMembers(Vector(1f, 2f, 3f));

        Assert.That((float)position.Y, Is.EqualTo(2f));
    }

    // A struct inside a struct gets wrapped too and an object address inside it reads as an IntPtr.
    [Test]
    public void Member_ANestedStruct_ReturnsMembers()
    {
        dynamic transform = new StructMembers(new StructValue("Transform", ["Location", "Owner"], [Vector(4f, 5f, 6f), new Address(0x40)]));

        using (Assert.EnterMultipleScope())
        {
            Assert.That((float)transform.Location.Z, Is.EqualTo(6f));
            Assert.That((IntPtr)transform.Owner, Is.EqualTo(new IntPtr(0x40)));
        }
    }

    // == on 2 dynamic objects compares references, so current.t.Location == old.t.Location needs the same object from both reads.
    [Test]
    public void Member_ANestedStructReadTwice_ReturnsTheSameObject()
    {
        dynamic transform = new StructMembers(new StructValue("Transform", ["Location"], [Vector(4f, 5f, 6f)]));

        Assert.That((bool)(transform.Location == transform.Location), Is.True);
    }

    // A lookup is case-sensitive like in the engines. The message lists the members in the right case.
    [Test]
    public void Member_ANameInAnotherCase_ThrowsWithTheNames()
    {
        dynamic position = new StructMembers(Vector(1f, 2f, 3f));

        Assert.That(() => _ = position.y, Throws.InvalidOperationException.With.Message.EqualTo("Vector doesn't have a member y. Members: X, Y, Z."));
    }

    // 2 members that only differ by case each read with their exact name.
    [Test]
    public void Member_TwoNamesThatDifferByCase_TakesTheExactOne()
    {
        dynamic value = new StructMembers(new StructValue("Pair", ["Id", "ID"], [1, 2]));

        using (Assert.EnterMultipleScope())
        {
            Assert.That((int)value.Id, Is.EqualTo(1));
            Assert.That((int)value.ID, Is.EqualTo(2));
        }
    }

    // The message lists the members, so a script author sees the right spelling.
    [Test]
    public void Member_AMissingName_ThrowsWithTheNames()
    {
        dynamic position = new StructMembers(Vector(1f, 2f, 3f));

        Assert.That(() => _ = position.W, Throws.InvalidOperationException.With.Message.EqualTo("Vector doesn't have a member W. Members: X, Y, Z."));
    }

    // vars.Log(current.pos) writes the text of the struct value.
    [Test]
    public void ToString_AVector_ReturnsTheTextOfTheStructValue()
    {
        Assert.That(new StructMembers(Vector(1f, 2f, 3f)).ToString(), Is.EqualTo("Vector(X: 1, Y: 2, Z: 3)"));
    }

    // A watcher reports a change only when a member changes, so 2 wrappers of equal values are equal.
    [Test]
    public void Equals_2WrappersOfEqualValues_AreEqual()
    {
        StructMembers first = new(Vector(1f, 2f, 3f));
        StructMembers second = new(Vector(1f, 2f, 3f));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first, Is.EqualTo(second));
            Assert.That(first.GetHashCode(), Is.EqualTo(second.GetHashCode()));
            Assert.That(first, Is.Not.EqualTo(new StructMembers(Vector(1f, 2f, 4f))));
        }
    }

    private static StructValue Vector(float x, float y, float z)
    {
        return new StructValue("Vector", ["X", "Y", "Z"], [x, y, z]);
    }
}
