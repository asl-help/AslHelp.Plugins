using AslHelp.Engines;
using AslHelp.Memory;
using AslHelp.Plugins.Members;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace AslHelp.Plugins.Tests.Members;

public sealed class ScriptValueTests
{
    // A set of objects reaches a script as a set of IntPtr.
    [Test]
    public void From_ASetOfAddresses_GivesASetOfIntPtr()
    {
        HashSet<Address> set = [new(0x10), new(0x20)];

        var converted = (HashSet<IntPtr>)ScriptValue.From(set)!;

        Assert.That(converted.SetEquals([new IntPtr(0x10), new IntPtr(0x20)]), Is.True);
    }

    // Only the values are objects, so the keys stay strings.
    [Test]
    public void From_AMapWithAddressValues_GivesIntPtrValues()
    {
        Dictionary<string, Address> map = new() { ["owner"] = new(0x30) };

        Assert.That(ScriptValue.From(map), Is.EqualTo(new Dictionary<object, object?> { ["owner"] = new IntPtr(0x30) }));
    }

    // An object key and a struct value both convert, so the script gets IntPtr keys and members by name.
    [Test]
    public void From_AMapWithAddressKeysAndStructValues_ConvertsBoth()
    {
        Dictionary<Address, StructValue> map = new() { [new(0x10)] = Vector(4f) };

        dynamic converted = ScriptValue.From(map)!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That((object)converted, Is.TypeOf<Dictionary<object, object?>>());
            Assert.That((float)converted[new IntPtr(0x10)].X, Is.EqualTo(4f));
        }
    }

    // Struct keys convert to members, which compare by value, so a lookup with an equal struct finds the pair.
    [Test]
    public void From_AMapWithStructKeys_FindsThePairByAnEqualStruct()
    {
        Dictionary<StructValue, int> scores = new() { [Vector(1f)] = 3 };
        Dictionary<StructValue, Address> owners = new() { [Vector(1f)] = new(0x40) };
        Dictionary<StructValue, StructValue> links = new() { [Vector(1f)] = Vector(2f) };

        var convertedScores = (Dictionary<object, object?>)ScriptValue.From(scores)!;
        var convertedOwners = (Dictionary<object, object?>)ScriptValue.From(owners)!;
        var convertedLinks = (Dictionary<object, object?>)ScriptValue.From(links)!;
        StructMembers key = new(Vector(1f));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(convertedScores[key], Is.EqualTo(3));
            Assert.That(convertedOwners[key], Is.EqualTo(new IntPtr(0x40)));
            Assert.That(convertedLinks[key], Is.EqualTo(new StructMembers(Vector(2f))));
        }
    }

    // The merged plugin makes Address internal and dynamic doesn't bind a map of it, so an empty map of objects still gets a new map.
    [Test]
    public void From_AnEmptyMapOfAddresses_GivesAnEmptyObjectMap()
    {
        Assert.That(ScriptValue.From(new Dictionary<Address, Address>()), Is.TypeOf<Dictionary<object, object?>>().And.Empty);
    }

    // A map of numbers doesn't need a conversion, so the script gets the instance of the path.
    [Test]
    public void From_AMapOfNumbers_KeepsTheInstance()
    {
        Dictionary<string, int> scores = new() { ["boss"] = 3 };

        Assert.That(ScriptValue.From(scores), Is.SameAs(scores));
    }

    // 10000 keys convert 1 by 1 and none get lost.
    [Test]
    public void From_ALargeMap_KeepsEveryPair()
    {
        var map = Enumerable.Range(1, 10_000).ToDictionary(static i => new Address((ulong)i * 8), static i => i);

        var converted = (Dictionary<object, object?>)ScriptValue.From(map)!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(converted, Has.Count.EqualTo(10_000));
            Assert.That(converted[new IntPtr(10_000 * 8)], Is.EqualTo(10_000));
        }
    }

    // An address with the top bit set doesn't fit a positive IntPtr, so it keeps its bits instead of throwing.
    [Test]
    public void From_AnAddressWithTheTopBitSet_KeepsItsBits()
    {
        Assert.That(ScriptValue.From(new Address(0xFFFF_8000_0000_0010)), Is.EqualTo(unchecked((IntPtr)(long)0xFFFF_8000_0000_0010)));
    }

    // A set of numbers and a string are values a script reads as they are.
    [Test]
    public void From_ASetOfNumbersAndAString_KeepsTheInstances()
    {
        HashSet<int> numbers = [1, 2];
        string text = "player";

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ScriptValue.From(numbers), Is.SameAs(numbers));
            Assert.That(ScriptValue.From(text), Is.SameAs(text));
        }
    }

    private static StructValue Vector(float x)
    {
        return new("Vector", ["X"], [x]);
    }
}
