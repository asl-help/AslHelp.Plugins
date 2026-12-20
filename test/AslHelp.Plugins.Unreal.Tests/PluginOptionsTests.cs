using AslHelp.Plugins.Tests;
using NUnit.Framework;
using System;
using System.Diagnostics;
using System.IO;

namespace AslHelp.Plugins.Unreal.Tests;

public sealed class PluginOptionsTests
{
    private static readonly string[] _profiles = ["p.json"];

    private string _folder = "";
    private Process? _game;
    private Plugin? _plugin;

    [SetUp]
    public void SetUp()
    {
        _folder = Path.Combine(Path.GetTempPath(), "AslHelp.Plugins.Unreal.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
        _game = Process.GetCurrentProcess();
        _plugin = new(new FakeScriptHost { Game = _game, ScriptPath = Path.Combine(_folder, "Game.asl") });
    }

    [TearDown]
    public void TearDown()
    {
        _plugin?.Shutdown();
        _game?.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    // A file and an object both take unreal next to the base keys. The plugin reads the documents of profiles on the 1st use.
    [TestCase(true)]
    [TestCase(false)]
    public void Initialize_OptionsWithVersionConfigurationAndProfiles_KeepsThem(bool fromFile)
    {
        if (fromFile)
        {
            File.WriteAllText(
                Path.Combine(_folder, "game.jsonc"),
                """{ "gameName": "Game", "unreal": { "version": "4.19.2", "configuration": "development", "profiles": [ "p.json" ] } }""");
            _plugin!.Initialize("game.jsonc");
        }
        else
        {
            _plugin!.Initialize(new { gameName = "Game", unreal = new { version = "4.19.2", configuration = "development", profiles = _profiles } });
        }

        Assert.That(
            () => _plugin.Unreal,
            Throws.InvalidOperationException.With.Message.StartsWith($"Can't read the profile {Path.Combine(_folder, "p.json")}."));
    }

    // The members of unreal in an object match in any letter case, like the base keys.
    [Test]
    public void Initialize_AnObjectWithPascalCaseUnrealMembers_KeepsThem()
    {
        _plugin!.Initialize(new { Unreal = new { Version = "4.19.2", Profiles = _profiles } });

        Assert.That(
            () => _plugin.Unreal,
            Throws.InvalidOperationException.With.Message.StartsWith($"Can't read the profile {Path.Combine(_folder, "p.json")}."));
    }

    // A file can set 1 option of unreal with a colon key.
    [Test]
    public void Initialize_FileWithAColonKey_SetsTheUnrealOption()
    {
        File.WriteAllText(Path.Combine(_folder, "game.jsonc"), """{ "unreal:profiles": [ "p.json" ] }""");
        _plugin!.Initialize("game.jsonc");

        Assert.That(
            () => _plugin.Unreal,
            Throws.InvalidOperationException.With.Message.StartsWith($"Can't read the profile {Path.Combine(_folder, "p.json")}."));
    }

    // The configuration is a choice, so a typo fails in startup {} with the spellings it takes.
    [Test]
    public void Initialize_AnUnknownConfiguration_ThrowsWithTheChoices()
    {
        Assert.That(
            () => _plugin!.Initialize(new { unreal = new { configuration = "debug" } }),
            Throws.InvalidOperationException.With.Message.Contains("debug").And.Message.Contains("shipping").And.Message.Contains("development"));
    }

    // The binder checks the keys of the nested object, so the unknown key profile fails in startup {} and not on the 1st attach.
    [Test]
    public void Initialize_AnUnknownUnrealKey_ThrowsWithTheKey()
    {
        Assert.That(
            () => _plugin!.Initialize(new { unreal = new { profile = "p.json" } }),
            Throws.InvalidOperationException.With.Message.Contains("profile"));
    }

    // The version is checked like the configuration, so text that isn't an engine version fails in startup {} and not on each attach.
    // A UDK release like 2010-09 isn't a version, because a UDK version is 3 and the engine build.
    [TestCase("abc")]
    [TestCase("2010-09")]
    public void Initialize_AVersionThatIsntAnEngineVersion_ThrowsWithTheOptionAndTheText(string version)
    {
        Assert.That(
            () => _plugin!.Initialize(new { unreal = new { version } }),
            Throws.InvalidOperationException.With.Message.Contains("version").And.Message.Contains($"'{version}' isn't an Unreal Engine version"));
    }

    // A UDK version is 3 and the engine build, so 3.7258 passes the check like 4.27.2.
    [TestCase("3.7258")]
    [TestCase("4.27.2")]
    public void Initialize_AUdkAndAnUnreal4Version_Pass(string version)
    {
        Assert.That(() => _plugin!.Initialize(new { unreal = new { version } }), Throws.Nothing);
    }
}
