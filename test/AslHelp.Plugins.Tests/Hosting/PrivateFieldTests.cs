using AslHelp.Plugins.Hosting;
using LiveSplit.ASL;
using LiveSplit.ComponentUtil;
using NUnit.Framework;
using System.Diagnostics;

namespace AslHelp.Plugins.Tests.Hosting;

public sealed class PrivateFieldTests
{
    // The getter reads the private field of the instance it gets.
    [Test]
    public void Getter_OfAPrivateField_ReadsTheValue()
    {
        var getName = PrivateField.Getter<Owner, string>("_name");

        Assert.That(getName(new Owner("player")), Is.EqualTo("player"));
    }

    // The getter reads back each value the setter writes, including null.
    [Test]
    public void Setter_OfAPrivateField_WritesTheValue()
    {
        var getName = PrivateField.Getter<Owner, string>("_name");
        var setName = PrivateField.Setter<Owner, string>("_name");
        Owner owner = new("player");

        setName(owner, "boss");
        string? renamed = getName(owner);
        setName(owner, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(renamed, Is.EqualTo("boss"));
            Assert.That(getName(owner), Is.Null);
        }
    }

    // The message has the owner, the field and its type, so a LiveSplit update that renames a field shows which one.
    [Test]
    public void Getter_OfAMissingField_ThrowsWithTheOwnerAndTheField()
    {
        Assert.That(
            () => PrivateField.Getter<Owner, string>("_title"),
            Throws.InvalidOperationException.With.Message.EndsWith("Owner._title of type String. This LiveSplit version isn't supported."));
    }

    // A field of another type fails when the getter is created, with the field and the type in the message.
    [Test]
    public void Getter_OfAFieldOfAnotherType_ThrowsWhenCreated()
    {
        Assert.That(
            () => PrivateField.Getter<Owner, Process>("_name"),
            Throws.InvalidOperationException.With.Message.Contains("Owner._name of type Process"));
    }

    // The host reads these fields of the LiveSplit submodule, so a submodule update that renames one fails in this test and not only
    // in the LiveSplit tests.
    [Test]
    public void Getter_OfTheScriptFields_FindsThemInTheReferencedLiveSplit()
    {
        Assert.That(
            static () =>
            {
                _ = PrivateField.Getter<ASLScript, Process>("_game");
                _ = PrivateField.Setter<ASLScript, Process>("_game");
                _ = PrivateField.Getter<ASLScript, ASLScript.Methods>("_methods");
                _ = PrivateField.Getter<ASLScript, ASLSettings>("_settings");
            },
            Throws.Nothing);
    }

    // The plugin watchers raise the events of LiveSplit through these fields, so a LiveSplit change to the events fails in this test.
    [Test]
    public void Getter_OfTheOnChangedFields_FindsThemInTheReferencedLiveSplit()
    {
        Assert.That(
            static () =>
            {
                _ = PrivateField.Getter<MemoryWatcher<int>, MemoryWatcher<int>.DataChangedEventHandler>("OnChanged");
                _ = PrivateField.Getter<StringWatcher, StringWatcher.StringChangedEventHandler>("OnChanged");
            },
            Throws.Nothing);
    }

    // A field LiveSplit made readonly can't take a write, so the setter fails when created and the message points at LiveSplit.
    [Test]
    public void Setter_OfAReadonlyField_ThrowsWhenCreated()
    {
        Assert.That(
            () => PrivateField.Setter<Owner, string>("_id"),
            Throws.InvalidOperationException.With.Message.EndsWith("Owner._id is readonly. This LiveSplit version isn't supported."));
    }
}

// Keep the values in private fields like ASLScript keeps _game. Clear and ToString use them, so the analyzers leave them as they are.
file sealed class Owner(string name)
{
    private readonly string _id = "id";
    private string? _name = name;

    public void Clear()
    {
        _name = null;
    }

    public override string ToString()
    {
        return _name ?? _id;
    }
}
