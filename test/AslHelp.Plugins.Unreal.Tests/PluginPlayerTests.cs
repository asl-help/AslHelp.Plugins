using AslHelp.Plugins.Tests;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace AslHelp.Plugins.Unreal.Tests;

public sealed class PluginPlayerTests
{
    private FakeScriptHost _host = new();
    private Plugin? _plugin;
    private TraceRecorder? _trace;

    [SetUp]
    public void SetUp()
    {
        _host = new() { ScriptPath = Path.Combine(Path.GetTempPath(), "Game.asl") };
        _plugin = new(_host);
        _trace = new();
    }

    [TearDown]
    public void TearDown()
    {
        _plugin?.Shutdown();
        _trace?.Dispose();
    }

    // The plugin detects 4.19.2 from the stamp of the executable and picks the shipped document. Kind and OldKind both map to byte.
    [Test]
    public void GWorld_RealPlayerWithoutAProfilePath_MapsFixtureValuesIntoCurrent()
    {
        using var player = FixturePlayer.Lock();
        dynamic plugin = Init(player);

        var clock = Stopwatch.StartNew();
        var data = plugin.Unreal.GWorld.AuthorityGameMode.FixtureData;
        TestContext.Out.WriteLine($"1st attach: {clock.Elapsed.TotalSeconds:0.00} s");
        plugin.Watchers["hp"] = data.Hp;
        plugin.Watchers["intValue"] = data.IntValue;
        plugin.Watchers["x"] = data.Coord.X;
        plugin.Watchers["text"] = data.StringValue;
        plugin.Watchers["floatValue"] = data.FloatValue;
        plugin.Watchers["boolValue"] = data.BoolValue;
        plugin.Watchers["kind"] = data.Kind;
        plugin.Watchers["oldKind"] = data.OldKind;
        plugin.Watchers["name"] = data.NameValue;
        var current = Update(1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(current["hp"], Is.TypeOf<int>().And.InRange(1, 1000));
            Assert.That(current["intValue"], Is.EqualTo(1337));
            Assert.That(current["x"], Is.EqualTo(7));
            Assert.That(current["text"], Is.EqualTo("hello-fixture"));
            Assert.That(current["floatValue"], Is.TypeOf<float>().And.EqualTo(3.5f));
            Assert.That(current["boolValue"], Is.TypeOf<bool>().And.True);
            Assert.That(current["kind"], Is.TypeOf<byte>().And.EqualTo(1));
            Assert.That(current["oldKind"], Is.TypeOf<byte>().And.EqualTo(1));
            Assert.That(current["name"], Is.EqualTo("fixture-name"));
            Assert.That(_trace!.Texts, Has.One.EndsWith("unreal version: 4.19.2"));
            Assert.That(_trace.Texts, Has.One.EndsWith("unreal platform: win-x64-shipping"));
            Assert.That(_trace.Texts, Has.One.EndsWith("unreal profile: Profiles/unreal4-4.18.3-win-x64-shipping.json"));
            Assert.That(_trace.Texts, Has.One.EndsWith("unreal attach: ok"));
        }
    }

    // The viewport of GEngine has the world of the game, so a chain from GEngine reaches the same fixture data.
    [Test]
    public void GEngine_RealPlayer_ReachesTheFixtureData()
    {
        using var player = FixturePlayer.Lock();
        dynamic plugin = Init(player);

        plugin.Watchers["intValue"] = plugin.Unreal.GEngine.GameViewport.World.AuthorityGameMode.FixtureData.IntValue;
        var current = Update(1);

        Assert.That(current["intValue"], Is.EqualTo(1337));
    }

    // The lookup goes package, class, members, live objects. Each instance starts a chain.
    [Test]
    public void GetPackage_RealPlayer_FindsClassesPropertiesAndInstances()
    {
        using var player = FixturePlayer.Lock();
        dynamic plugin = Init(player);

        var package = plugin.Unreal.GetPackage("/Script/Fixture");
        var items = package.GetClass("FixtureItem");
        var data = package.FixtureData;
        object[] instances = items.GetInstances();
        dynamic first = instances[0];
        plugin.Watchers["itemName"] = first.ItemName;
        plugin.Watchers["intValue"] = data.GetInstances()[0].IntValue;
        var current = Update(1);
        string[] classNames = [.. ((IEnumerable<object>)package.GetClasses()).Select(static klass => klass.ToString()!)];
        string[] propertyNames = [.. ((IEnumerable<object>)data.GetProperties()).Select(static property => property.ToString()!)];
        string[] packageNames = [.. ((IEnumerable<object>)plugin.Unreal.GetPackages()).Select(static found => found.ToString()!)];
        object[] derived = plugin.Unreal.GetPackage("/Script/Engine").GetClass("GameModeBase").GetDerivedClasses();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(package.ToString(), Is.EqualTo("/Script/Fixture"));
            Assert.That(items.ToString(), Is.EqualTo("FixtureItem"));
            Assert.That(instances, Has.Length.EqualTo(2));
            Assert.That(current["itemName"], Is.EqualTo("sword").Or.EqualTo("shield"));
            Assert.That(current["intValue"], Is.EqualTo(1337));
            Assert.That(classNames, Does.Contain("FixtureData").And.Contain("FixtureItem").And.Contain("FixtureGameMode"));
            Assert.That(propertyNames, Has.Some.Match(@"^IntProperty Hp @ 0x[0-9A-F]+ \(4 bytes\)$"));
            Assert.That(data.GetProperty("IntValue").ToString(), Does.StartWith("IntProperty IntValue @ 0x"));
            Assert.That(packageNames, Does.Contain("/Script/Fixture").And.Contain("/Script/Engine"));
            Assert.That(derived.Select(static klass => klass.ToString()), Does.Contain("FixtureGameMode"));
        }
    }

    // A package, a class, a property, a chain member and Count each throw in another case.
    [Test]
    public void GetPackage_NamesInAnotherCase_Throw()
    {
        using var player = FixturePlayer.Lock();
        dynamic plugin = Init(player);

        var package = plugin.Unreal.GetPackage("/Script/Fixture");
        var data = plugin.Unreal.GWorld.AuthorityGameMode.FixtureData;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => plugin.Unreal.GetPackage("/script/fixture"), Throws.InvalidOperationException.With.Message.Contains("/script/fixture"));
            Assert.That(
                () => package.GetClass("fixturedata"),
                Throws.InvalidOperationException.With.Message.EqualTo("Package /Script/Fixture doesn't have a class fixturedata."));
            Assert.That(() => package.fixturedata, Throws.InvalidOperationException.With.Message.Contains("fixturedata"));
            Assert.That(() => package.FixtureData.GetProperty("intvalue"), Throws.InvalidOperationException.With.Message.Contains("intvalue"));
            Assert.That(() => plugin.Read(data.hp), Throws.InvalidOperationException.With.Message.Contains("property hp"));
            Assert.That(() => plugin.Read(data.Items.count), Throws.InvalidOperationException.With.Message.Contains("member count"));
        }
    }

    // Each failed lookup throws the text of the library at the line of the script.
    [Test]
    public void GetPackage_AnUnknownNameOrClass_ThrowsWithTheNames()
    {
        using var player = FixturePlayer.Lock();
        dynamic plugin = Init(player);
        var package = plugin.Unreal.GetPackage("/Script/Fixture");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => plugin.Unreal.GetPackage("/Script/Missing"), Throws.InvalidOperationException.With.Message.Contains("/Script/Missing"));
            Assert.That(
                () => package.GetClass("Missing"),
                Throws.InvalidOperationException.With.Message.EqualTo("Package /Script/Fixture doesn't have a class Missing."));
            Assert.That(() => package.Missing, Throws.InvalidOperationException.With.Message.Contains("Missing"));
            Assert.That(() => package.FixtureData.GetProperty("Hpp"), Throws.InvalidOperationException.With.Message.Contains("Hpp"));
        }
    }

    // 4.19 doesn't have UGameInstance.SubsystemCollection, so GetSubsystem throws the reason of the library.
    [Test]
    public void GetSubsystem_OnA419Profile_Throws()
    {
        using var player = FixturePlayer.Lock();
        dynamic plugin = Init(player);

        Assert.That(() => plugin.Unreal.GetSubsystem("MySubsystem"), Throws.InvalidOperationException.With.Message.Contains("4.22"));
    }

    // A struct gives its members by name, an index and a key read 1 item and Count reads the items or the member Count of an object.
    [Test]
    public void Watchers_AStructAnItemAKeyAndCount_MapThem()
    {
        using var player = FixturePlayer.Lock();
        dynamic plugin = Init(player);

        var data = plugin.Unreal.GWorld.AuthorityGameMode.FixtureData;
        plugin.Watchers["coord"] = data.Coord;
        plugin.Watchers["second"] = data.IntArray[1];
        plugin.Watchers["two"] = data.Dict["two"];
        plugin.Watchers["items"] = data.Items.Count;
        plugin.Watchers["itemCount"] = data.Items[1].Count;
        plugin.Watchers["item"] = data.Items[1];
        var current = Update(1);
        dynamic coord = current["coord"]!;

        using (Assert.EnterMultipleScope())
        {
            Assert.That((int)coord.X, Is.EqualTo(7));
            Assert.That((int)coord.Y, Is.EqualTo(9));
            Assert.That(current["second"], Is.EqualTo(200));
            Assert.That(current["two"], Is.EqualTo(2));
            Assert.That(current["items"], Is.EqualTo(2));
            Assert.That(current["itemCount"], Is.EqualTo(3));
            Assert.That(current["item"], Is.TypeOf<IntPtr>().And.Not.EqualTo(IntPtr.Zero));
        }
    }

    // Text in brackets after an object or a struct reads the member it spells, also one that isn't a C# identifier.
    [Test]
    public void Read_AMemberNameInBrackets_ReadsTheSameValueAsTheDottedMember()
    {
        using var player = FixturePlayer.Lock();
        dynamic plugin = Init(player);

        var data = plugin.Unreal.GWorld.AuthorityGameMode.FixtureData;
        object intValue = plugin.Read(data.IntValue);
        object x = plugin.Read(data.Coord.X);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((object)plugin.Read(data["IntValue"]), Is.TypeOf<int>().And.EqualTo(intValue));
            Assert.That((object)plugin.Read(data.Coord["X"]), Is.TypeOf<int>().And.EqualTo(x));
        }
    }

    // A step doesn't read the game, so the misspelled member only fails when Read reaches it.
    [Test]
    public void Read_AMisspelledMember_ThrowsWithTheClassAndTheMember()
    {
        using var player = FixturePlayer.Lock();
        dynamic plugin = Init(player);
        plugin.Watchers["intValue"] = plugin.Unreal.GWorld.AuthorityGameMode.FixtureData.IntValue;
        var current = Update(1);
        var data = plugin.Unreal.GWorld.AuthorityGameMode.FixtureData;
        var typo = data.Hpp;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(current["intValue"], Is.EqualTo(1337));
            Assert.That(() => plugin.Read(typo), Throws.InvalidOperationException.With.Message.Contains("FixtureData").And.Message.Contains("Hpp"));
        }
    }

    // The misspelled member of the real class returns false instead of throwing and the member next to it reads.
    [Test]
    public void TryRead_AMisspelledMemberAndAnExistingOne_ReturnsFalseAndTrue()
    {
        using var player = FixturePlayer.Lock();
        dynamic plugin = Init(player);
        var data = plugin.Unreal.GWorld.AuthorityGameMode.FixtureData;

        bool failed = plugin.TryRead(out object? typo, data.Hpp);
        bool read = plugin.TryRead<int>(out int intValue, data.IntValue);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(failed, Is.False);
            Assert.That(typo, Is.Null);
            Assert.That(read, Is.True);
            Assert.That(intValue, Is.EqualTo(1337));
        }
    }

    // EngineVersion is the detected version and ProfileName the resource name of the shipped document.
    [Test]
    public void Unreal_RealPlayer_GivesTheEngineVersionAndTheProfileName()
    {
        using var player = FixturePlayer.Lock();
        dynamic plugin = Init(player);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plugin.Unreal.EngineVersion, Is.EqualTo("4.19.2"));
            Assert.That(plugin.Unreal.ProfileName, Is.EqualTo("Profiles/unreal4-4.18.3-win-x64-shipping.json"));
        }
    }

    // A document of profiles comes after the shipped documents, so it wins for the versions it lists.
    [Test]
    public void Unreal_AnExtraProfileDocument_WinsOverTheShippedDocument()
    {
        string profilePath = FixturePlayer.RequireProfilePath();
        using var player = FixturePlayer.Lock();
        dynamic plugin = Init(player, new { unreal = new { profiles = new[] { profilePath } } });

        plugin.Watchers["intValue"] = plugin.Unreal.GWorld.AuthorityGameMode.FixtureData.IntValue;
        var current = Update(1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plugin.Unreal.ProfileName, Is.EqualTo(profilePath));
            Assert.That(current["intValue"], Is.EqualTo(1337));
            Assert.That(_trace!.Texts, Has.One.EndsWith("unreal profile: " + profilePath));
        }
    }

    // LiveSplit gives a new Process object for the new player, so the plugin attaches again and returns a new surface.
    [Test]
    public void Unreal_AfterThePlayerRestarts_AttachesToTheNewProcess()
    {
        using var player = FixturePlayer.Lock();
        dynamic plugin = Init(player);
        object first = plugin.Unreal;

        LiveSplitFolder.Stop(_host.Game!);
        plugin.Exit();
        _host.Game = player.Start();
        object second = plugin.Unreal;
        plugin.Watchers["intValue"] = plugin.Unreal.GWorld.AuthorityGameMode.FixtureData.IntValue;
        var current = Update(1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(second, Is.Not.SameAs(first));
            Assert.That(current["intValue"], Is.EqualTo(1337));
        }
    }

    private dynamic Init(FixturePlayer player, object? options = null)
    {
        _host.Game = player.Start();

        if (options is null)
        {
            _plugin!.Initialize();
        }
        else
        {
            _plugin!.Initialize(options);
        }

        _host.CurrentAction = "init";

        return _plugin;
    }

    private Dictionary<string, object?> Update(int count)
    {
        _host.CurrentAction = "update";
        Dictionary<string, object?> current = [];
        for (int i = 0; i < count; i++)
        {
            _plugin!.Update();
            _plugin.Watchers.MapTo(current);
        }

        return current;
    }
}
