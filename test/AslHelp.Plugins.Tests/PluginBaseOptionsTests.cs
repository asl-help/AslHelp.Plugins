using AslHelp.Plugins.Options;
using AslHelp.Plugins.Settings;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace AslHelp.Plugins.Tests;

public sealed class PluginBaseOptionsTests
{
    private string _folder = "";
    private FakeScriptHost _host = new();
    private TraceRecorder? _trace;

    [SetUp]
    public void SetUp()
    {
        _folder = Path.Combine(Path.GetTempPath(), "AslHelp.Plugins.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
        _host = new() { ScriptPath = Path.Combine(_folder, "Game.asl") };
        _trace = new();
    }

    [TearDown]
    public void TearDown()
    {
        _trace?.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    // The game name comes from the script file and the level lets a script line through.
    [Test]
    public void Initialize_WithoutOptions_UsesTheDefaults()
    {
        FakePlugin plugin = new(_host);

        plugin.Initialize();
        plugin.Log("hp: 5");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_trace!.Texts, Does.Contain("[info] [Game] hp: 5"));
            Assert.That(_host.Settings, Is.Empty);
            Assert.That(Directory.GetFiles(_folder), Is.Empty);
        }
    }

    // A jsonc file can have comments, trailing commas and the $schema key of an editor.
    [Test]
    public void Initialize_WithAnOptionsFile_ReadsCommentsAndTrailingCommas()
    {
        string path = WriteOptions("""
            {
                // The schema of the editor.
                "$schema": "../schemas/plugin-options.schema.json",
                "gameName": "Live",
                "logLevel": "warning",
            }
            """);
        FakePlugin plugin = new(_host);

        plugin.Initialize(path);
        plugin.Log("hp: 5");
        plugin.LogFormat("{0}", "no");

        Assert.That(_trace!.Texts, Is.Empty);
    }

    // The working directory of LiveSplit isn't the folder of the script.
    [Test]
    public void Initialize_WithARelativePath_ReadsTheFileBesideTheScript()
    {
        WriteOptions("""{ "gameName": "Live" }""");
        FakePlugin plugin = new(_host);
        string workingDirectory = Environment.CurrentDirectory;

        try
        {
            Environment.CurrentDirectory = Path.GetTempPath();
            plugin.Initialize("game.jsonc");
        }
        finally
        {
            Environment.CurrentDirectory = workingDirectory;
        }

        plugin.Log("hp: 5");

        Assert.That(_trace!.Texts, Does.Contain("[info] [Live] hp: 5"));
    }

    // The message has the full path, so the author sees which folder the plugin looked in.
    [Test]
    public void Initialize_WithAMissingFile_ThrowsWithThePath()
    {
        FakePlugin plugin = new(_host);

        Assert.That(
            () => plugin.Initialize("missing.jsonc"),
            Throws.InvalidOperationException.With.Message.Contains(Path.Combine(_folder, "missing.jsonc")));
    }

    // A parse error has the line and the column of the file and doesn't set anything on vars.
    [Test]
    public void Initialize_WithBrokenJson_ThrowsWithTheFileAndTheLine()
    {
        string path = WriteOptions("""{ "gameName": }""");
        FakePlugin plugin = new(_host);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                () => plugin.Initialize(path),
                Throws.InvalidOperationException.With.Message.Contains(path + "(1,"));
            Assert.That(_host.Vars, Is.Empty);
        }
    }

    // The options are 1 object with a key per option.
    [Test]
    public void Initialize_WithAnArrayAsTheDocument_ThrowsWithTheFile()
    {
        string path = WriteOptions("""[ { "gameName": "Live" } ]""");
        FakePlugin plugin = new(_host);

        Assert.That(
            () => plugin.Initialize(path),
            Throws.InvalidOperationException.With.Message.Contains(path).And.Message.Contains("must be an object"));
    }

    // A typo fails instead of binding to nothing and the message lists the keys of every part.
    [Test]
    public void Initialize_WithAnUnknownKey_ThrowsWithTheKey()
    {
        string path = WriteOptions("""{ "gameNam": "Live" }""");
        FakePlugin plugin = new(_host);

        Assert.That(
            () => plugin.Initialize(path),
            Throws.InvalidOperationException.With.Message.Contains("'gameNam' isn't an option")
                .And.Message.Contains("gameName, logFiles, logLevel, settings, versions, engineBackend, engineVersion"));
    }

    // The reader checks the keys of nested objects and its message reaches the script.
    [Test]
    public void Initialize_WithAnUnknownNestedKey_ThrowsWithTheKey()
    {
        string path = WriteOptions("""{ "settings": { "boss": { "lable": "Boss" } } }""");
        FakePlugin plugin = new(_host);

        Assert.That(() => plugin.Initialize(path), Throws.InvalidOperationException.With.Message.Contains("'settings.boss.lable'"));
    }

    // A colon key sets 1 nested option without the objects around it.
    [Test]
    public void Initialize_WithColonKeys_SetsTheNestedOptions()
    {
        string path = WriteOptions("""
            {
                "settings:splits": { "label": "Splits", "children": { "mini": { } } },
                "settings:boss": { "label": "Boss" },
            }
            """);
        FakePlugin plugin = new(_host);

        plugin.Initialize(path);

        Assert.That(_host.Settings, Is.EquivalentTo(
        [
            new Setting("splits", "Splits", null, true, null),
            new Setting("mini", "mini", "splits", true, null),
            new Setting("boss", "Boss", null, true, null),
        ]));
    }

    // An object that a file spells out and also sets through a colon key is a mistake, so the file fails with both.
    [Test]
    public void Initialize_WithAnObjectAndAColonKeyIntoIt_ThrowsWithBoth()
    {
        string path = WriteOptions("""{ "settings": { "splits": { } }, "settings:boss": { } }""");
        FakePlugin plugin = new(_host);

        Assert.That(
            () => plugin.Initialize(path),
            Throws.InvalidOperationException.With.Message.Contains("'settings'").And.Message.Contains("'settings:boss'"));
    }

    // A value set in 2 places is a mistake, so the file fails instead of picking 1.
    [Test]
    public void Initialize_WithAColonKeyThatSetsAnOptionTwice_ThrowsWithTheKey()
    {
        string path = WriteOptions("""{ "settings": { "boss": null }, "settings:boss": null }""");
        FakePlugin plugin = new(_host);

        Assert.That(
            () => plugin.Initialize(path),
            Throws.InvalidOperationException.With.Message.Contains(path).And.Message.Contains("settings:boss"));
    }

    // The message lists the levels, so the author can pick 1.
    [Test]
    public void Initialize_WithAnUnknownLogLevel_ThrowsWithTheLevels()
    {
        string path = WriteOptions("""{ "logLevel": "loud" }""");
        FakePlugin plugin = new(_host);

        Assert.That(
            () => plugin.Initialize(path),
            Throws.InvalidOperationException.With.Message.Contains("\"loud\"").And.Message.Contains("debug"));
    }

    // A level matches in any letter case, so a script line passes with debug and a warning level hides it.
    [TestCase("debug", true)]
    [TestCase("Debug", true)]
    [TestCase("warning", false)]
    public void Initialize_WithALevelInAnyCase_FiltersLikeTheLevel(string level, bool written)
    {
        FakePlugin plugin = new(_host);

        plugin.Initialize(new { logLevel = level });
        plugin.Log("hp: 5");

        Assert.That(_trace!.Texts.Contains("[info] [Game] hp: 5"), Is.EqualTo(written));
    }

    // Options in code take the keys of the file.
    [Test]
    public void Initialize_WithAnAnonymousObject_BindsLikeTheFile()
    {
        FakePlugin plugin = new(_host);

        plugin.Initialize(new { gameName = "Live", logLevel = "debug" });
        plugin.Log("hp: 5");

        Assert.That(_trace!.Texts, Is.EqualTo(["[info] [Live] hp: 5"]));
    }

    // A member of an object matches its key in any letter case, so the members of C# in PascalCase work too.
    [Test]
    public void Initialize_AnObjectWithPascalCaseMembers_ReadsTheOptions()
    {
        FakePlugin plugin = new(_host);

        plugin.Initialize(new { GameName = "Live", LogLevel = "debug" });
        plugin.Log("hp: 5");

        Assert.That(_trace!.Texts, Is.EqualTo(["[info] [Live] hp: 5"]));
    }

    // A member of a nested object, of an object in an array and of an engine part matches in any letter case too.
    [Test]
    public void Initialize_AnObjectWithNestedPascalCaseMembers_ReadsTheNestedOptions()
    {
        FakePlugin plugin = new(_host);

        plugin.Initialize(new
        {
            LogFiles = new[] { new { Path = "run.log", MaxLines = 1000 } },
            Settings = new { Boss = new { Label = "Boss fight" } },
            EngineVersion = "4.27",
        });
        plugin.Log("hp: 5");
        plugin.Shutdown();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plugin.EngineOptions.Value.EngineVersion, Is.EqualTo("4.27"));
            Assert.That(_host.Settings, Is.EqualTo([new Setting("Boss", "Boss fight", null, true, null)]));
            Assert.That(File.ReadAllText(Path.Combine(_folder, "run.log")), Does.Contain("hp: 5"));
        }
    }

    // A setting id that is a key of a dictionary keeps its case, because only members match in any letter case.
    [Test]
    public void Initialize_WithASettingIdAsADictionaryKey_KeepsItsCase()
    {
        FakePlugin plugin = new(_host);

        plugin.Initialize(new { settings = new Dictionary<string, object> { { "Boss", new { label = "Boss" } } } });

        Assert.That(_host.Settings, Is.EqualTo([new Setting("Boss", "Boss", null, true, null)]));
    }

    // A setting id written as a member keeps its case, because settings["Boss"] reads it with the same spelling.
    [Test]
    public void Initialize_WithASettingIdAsAMember_KeepsItsCase()
    {
        FakePlugin plugin = new(_host);

        plugin.Initialize(new { settings = new { Boss = new { label = "Boss" } } });

        Assert.That(_host.Settings, Is.EqualTo([new Setting("Boss", "Boss", null, true, null)]));
    }

    // A value the serializer refuses fails like any other bad option and the message has the member.
    [Test]
    public void Initialize_WithAValueTheSerializerRefuses_ThrowsWithTheMember()
    {
        FakePlugin plugin = new(_host);

        Assert.That(
            () => plugin.Initialize(new { gameName = typeof(string) }),
            Throws.InvalidOperationException.With.Message.Contains("Initialize() object").And.Message.Contains("gameName"));
    }

    // Options in code get the same unknown key check as the file.
    [Test]
    public void Initialize_WithAnAnonymousObjectAndAnUnknownMember_ThrowsWithTheKey()
    {
        FakePlugin plugin = new(_host);

        Assert.That(
            () => plugin.Initialize(new { gameNam = "Live" }),
            Throws.InvalidOperationException.With.Message.Contains("'gameNam'"));
    }

    // A lambda cast to a delegate binds to Initialize(object), which doesn't take one.
    [Test]
    public void Initialize_WithADelegate_ThrowsWithTheType()
    {
        FakePlugin plugin = new(_host);
        Action<object> configure = _ => { };

        Assert.That(
            () => plugin.Initialize(configure),
            Throws.InvalidOperationException.With.Message.Contains("Action`1"));
    }

    // 1 flat file sets the options of the base and of the engine part.
    [Test]
    public void Initialize_WithAnEngineOption_BindsThePartOfTheEngine()
    {
        string path = WriteOptions("""{ "gameName": "Live", "engineVersion": "4.27", "engineBackend": "managed" }""");
        FakePlugin plugin = new(_host);

        plugin.Initialize(path);
        plugin.Log("hp: 5");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plugin.EngineOptions.Value.EngineVersion, Is.EqualTo("4.27"));
            Assert.That(plugin.EngineOptions.Value.EngineBackend, Is.EqualTo(FakeBackend.Managed));
            Assert.That(_trace!.Texts, Does.Contain("[info] [Live] hp: 5"));
        }
    }

    // The choice of the engine part gets the same check as the base options.
    [Test]
    public void Initialize_WithABadEngineOptionValue_ThrowsWithTheOption()
    {
        string path = WriteOptions("""{ "engineBackend": "fast" }""");
        FakePlugin plugin = new(_host);

        Assert.That(
            () => plugin.Initialize(path),
            Throws.InvalidOperationException.With.Message.Contains("'engineBackend'").And.Message.Contains("\"fast\""));
    }

    // An engine reads its options only after Initialize bound them.
    [Test]
    public void OptionsPartValue_BeforeInitialize_ThrowsWithInitialize()
    {
        FakePlugin plugin = new(_host);

        Assert.That(() => plugin.EngineOptions.Value, Throws.InvalidOperationException.With.Message.Contains("Initialize()"));
    }

    // 2 parts with the same key would split 1 option in 2, so the read and the schema fail with the key and the type.
    [Test]
    public void Initialize_APartWithAKeyOfAnotherPart_ThrowsWithTheKey()
    {
        ClashingPlugin plugin = new(_host);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                () => plugin.Initialize(),
                Throws.InvalidOperationException.With.Message.Contains("gameName").And.Message.Contains(nameof(ClashingOptions)));
            Assert.That(
                () => plugin.RenderOptionsSchema(),
                Throws.InvalidOperationException.With.Message.Contains("gameName").And.Message.Contains(nameof(ClashingOptions)));
        }
    }

    // A failed bind doesn't count, so the next Initialize still works and nothing opened a file.
    [Test]
    public void Initialize_AfterAFailedInitialize_WorksOnTheNextTry()
    {
        FakePlugin plugin = new(_host);

        var options = new { logFiles = new[] { new { path = "run.log" } }, logLevel = "loud" };

        Assert.That(() => plugin.Initialize(options), Throws.InvalidOperationException);
        plugin.Initialize();

        Assert.That(Directory.GetFiles(_folder), Is.Empty);
    }

    // An empty file isn't an object, so the parser fails with the file in the message.
    [Test]
    public void Initialize_WithAnEmptyFile_ThrowsWithThePath()
    {
        string path = WriteOptions("");
        FakePlugin plugin = new(_host);

        Assert.That(() => plugin.Initialize(path), Throws.InvalidOperationException.With.Message.Contains(path));
    }

    // An item of a dictionary or a list can't be null, so a null setting fails with its path.
    [TestCase("""{ "settings": { "boss": null } }""", "'settings.boss' can't be null.")]
    [TestCase("""{ "settings": { "splits": { "children": { "boss": null } } } }""", "'settings.splits.children.boss' can't be null.")]
    public void Initialize_WithANullSetting_ThrowsWithThePath(string text, string message)
    {
        string path = WriteOptions(text);
        FakePlugin plugin = new(_host);

        Assert.That(() => plugin.Initialize(path), Throws.InvalidOperationException.With.Message.Contains(message));
    }

    // An item of a list can't be null, so a null log file fails with its path and doesn't open a file.
    [Test]
    public void Initialize_WithANullLogFile_ThrowsWithThePath()
    {
        string path = WriteOptions("""{ "logFiles": [ null ] }""");
        FakePlugin plugin = new(_host);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => plugin.Initialize(path), Throws.InvalidOperationException.With.Message.Contains("'logFiles[0]' can't be null."));
            Assert.That(File.Exists(Path.Combine(_folder, "Game.log")), Is.False);
        }
    }

    // A null list or level reads like a missing key.
    [TestCase("""{ "logFiles": null }""")]
    [TestCase("""{ "logLevel": null }""")]
    [TestCase("""{ "settings": null }""")]
    [TestCase("""{ "settings": { "splits": { "children": null } } }""")]
    public void Initialize_WithANullOption_UsesTheDefault(string text)
    {
        string path = WriteOptions(text);
        FakePlugin plugin = new(_host);

        plugin.Initialize(path);
        plugin.Log("hp: 5");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_trace!.Texts, Is.EqualTo(["[info] [Game] hp: 5"]));
            Assert.That(_host.Settings, Has.Count.LessThanOrEqualTo(1));
        }
    }

    // The engine part fails after the base part bound, so the base keeps its defaults for the next try.
    [Test]
    public void Initialize_AfterABadEngineOption_KeepsTheBaseOptionsUnset()
    {
        FakePlugin plugin = new(_host);

        Assert.That(() => plugin.Initialize(new { gameName = "Live", engineBackend = "fast" }), Throws.InvalidOperationException);
        plugin.Initialize();
        plugin.Log("hp: 5");

        Assert.That(_trace!.Texts, Is.EqualTo(["[info] [Game] hp: 5"]));
    }

    // A dictionary binds by its keys and skips the $schema key like the file.
    [Test]
    public void Initialize_WithADictionary_BindsLikeTheFile()
    {
        FakePlugin plugin = new(_host);

        plugin.Initialize(new Dictionary<string, object?> { { "$schema", "x" }, { "gameName", "Live" } });
        plugin.Log("hp: 5");

        Assert.That(_trace!.Texts, Is.EqualTo(["[info] [Live] hp: 5"]));
    }

    // A number serializes to a JSON number, which can't have options.
    [Test]
    public void Initialize_WithANumber_ThrowsWithTheType()
    {
        FakePlugin plugin = new(_host);

        Assert.That(() => plugin.Initialize(5), Throws.InvalidOperationException.With.Message.Contains("Int32"));
    }

    // A path Windows can't have fails like a missing file, with the path in the message.
    [TestCase("game|1.jsonc")]
    [TestCase("game:1.jsonc")]
    public void Initialize_WithAnInvalidPath_ThrowsWithThePath(string path)
    {
        FakePlugin plugin = new(_host);

        Assert.That(() => plugin.Initialize(path), Throws.InvalidOperationException.With.Message.Contains(path));
    }

    // A folder and file name outside of ASCII reads like any other.
    [Test]
    public void Initialize_WithAUnicodePath_ReadsTheFile()
    {
        string folder = Path.Combine(_folder, "Spiel ü 日本");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "optionen ü.jsonc"), """{ "gameName": "Spiel ü" }""");
        FakePlugin plugin = new(new FakeScriptHost { ScriptPath = Path.Combine(folder, "Spiel.asl") });

        plugin.Initialize("optionen ü.jsonc");
        plugin.Log("hp: 5");

        Assert.That(_trace!.Texts, Is.EqualTo(["[info] [Spiel ü] hp: 5"]));
    }

    // 5000 settings in 1 file reach LiveSplit in the order of the file.
    [Test]
    public void Initialize_WithAHugeSettingsOption_KeepsTheOrder()
    {
        string[] ids = [.. Enumerable.Range(0, 5000).Select(static i => "s" + (4999 - i))];
        string path = WriteOptions("{ \"settings\": { " + string.Join(", ", ids.Select(static id => $"\"{id}\": {{}}")) + " } }");
        FakePlugin plugin = new(_host);

        plugin.Initialize(path);

        Assert.That(_host.Settings.Select(static setting => setting.Id), Is.EqualTo(ids));
    }

    // A version without a hash or a memory size would match every game, so Initialize fails before it changes vars.
    [Test]
    public void Initialize_VersionWithoutHashOrMemorySize_ThrowsWithTheEntry()
    {
        string path = WriteOptions("""{ "versions": [ { "version": "1.0" } ] }""");
        FakePlugin plugin = new(_host);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                () => plugin.Initialize(path),
                Throws.InvalidOperationException.With.Message.Contains("'versions[0]' requires one of hash, memorySize."));
            Assert.That(_host.Vars, Is.Empty);
        }
    }

    // Version returns the name, so an entry without one or a null entry fails with its position.
    [TestCase("""{ "versions": [ { "memorySize": 1 }, { "hash": null } ] }""", "'versions[0].version' is required.")]
    [TestCase("""{ "versions": [ { "version": "1.0", "memorySize": 1 }, { "version": "", "memorySize": 1 } ] }""", "'versions[1].version' can't be empty.")]
    [TestCase("""{ "versions": [ { "version": "1.0", "memorySize": 1 }, null ] }""", "'versions[1]' can't be null.")]
    public void Initialize_VersionWithoutName_ThrowsWithThePosition(string text, string message)
    {
        string path = WriteOptions(text);
        FakePlugin plugin = new(_host);

        Assert.That(() => plugin.Initialize(path), Throws.InvalidOperationException.With.Message.Contains(message));
    }

    // A hash is 64 hex digits, so a cut-off copy or another character fails with the key of the hash.
    [TestCase("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcde")]
    [TestCase("g123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef")]
    public void Initialize_VersionHashThatIsNotSha256_ThrowsWithTheKey(string hash)
    {
        string path = WriteOptions($$"""{ "versions": [ { "version": "1.0", "hash": "{{hash}}" } ] }""");
        FakePlugin plugin = new(_host);

        Assert.That(() => plugin.Initialize(path), Throws.InvalidOperationException.With.Message.Contains("'versions[0].hash' must match"));
    }

    // A size reads as a number or as 0x text, like the other whole numbers of the file.
    [Test]
    public void Initialize_VersionMemorySizeAsHexText_ReadsTheNumber()
    {
        using var game = Process.GetCurrentProcess();
        int size = game.MainModule.ModuleMemorySize;
        string path = WriteOptions($$"""{ "versions": [ { "version": "1.0", "memorySize": "0x{{size:X}}" } ] }""");
        FakePlugin plugin = new(new FakeScriptHost { Game = game, ScriptPath = _host.ScriptPath });

        plugin.Initialize(path);
        string version = plugin.Version;
        plugin.Shutdown();

        Assert.That(version, Is.EqualTo("1.0"));
    }

    private string WriteOptions(string text)
    {
        string path = Path.Combine(_folder, "game.jsonc");
        File.WriteAllText(path, text);

        return path;
    }
}

file sealed class ClashingPlugin : PluginBase
{
    public ClashingPlugin(FakeScriptHost scriptHost)
        : base(scriptHost)
    {
        _ = AddOptions<ClashingOptions>();
    }
}

file sealed class ClashingOptions
{
    public string? GameName { get; set; }
}
