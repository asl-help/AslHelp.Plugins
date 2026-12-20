using AslHelp.Plugins.Options;
using AslHelp.Plugins.Settings;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace AslHelp.Plugins.Tests;

// Feed the options reader hostile files and objects, which have to fail in startup {} with a message and leave vars alone.
public sealed class PluginBaseOptionsEdgeTests
{
    private static readonly int[] _numbers = [1, 2];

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

    // An editor on Windows can save the file with a byte order mark, which isn't part of the JSON.
    [Test]
    public void Initialize_AFileWithAByteOrderMark_ReadsTheOptions()
    {
        string path = Path.Combine(_folder, "game.jsonc");
        File.WriteAllText(path, """{ "gameName": "Live" }""", new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        FakePlugin plugin = new(_host);

        plugin.Initialize(path);
        plugin.Log("hp: 5");

        Assert.That(_trace!.Texts, Is.EqualTo(["[info] [Live] hp: 5"]));
    }

    // A file of only blanks or comments doesn't have an object, so it fails with the path like an empty file.
    [TestCase("   \r\n\t")]
    [TestCase("// only a comment")]
    [TestCase("/* only a comment */")]
    [TestCase("null")]
    [TestCase("\"gameName\"")]
    [TestCase("{")]
    [TestCase("}")]
    [TestCase("{ } { }")]
    public void Initialize_AFileWithoutOneObject_ThrowsWithThePath(string text)
    {
        string path = WriteOptions(text);
        FakePlugin plugin = new(_host);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => plugin.Initialize(path), Throws.InvalidOperationException.With.Message.Contains(path));
            Assert.That(_host.Vars, Is.Empty);
        }
    }

    // A game name of 1 million characters reaches the log line whole.
    [Test]
    public void Initialize_AHugeGameName_WritesItInTheLogLine()
    {
        string name = new('g', 1_000_000);
        string path = WriteOptions($$"""{ "gameName": "{{name}}" }""");
        FakePlugin plugin = new(_host);

        plugin.Initialize(path);
        plugin.Log("hp: 5");

        Assert.That(_trace!.Texts, Is.EqualTo([$"[info] [{name}] hp: 5"]));
    }

    // A setting tree nested deeper than the reader takes fails with the path instead of a stack overflow.
    [Test]
    public void Initialize_SettingsNested1000Deep_ThrowsWithThePath()
    {
        StringBuilder text = new("""{ "settings": { "s0": """);
        for (int i = 1; i < 1000; i++)
        {
            text.Append($$"""{ "children": { "s{{i}}": """);
        }

        text.Append("{ }").Append('}', 2 * 999).Append("} }");
        string path = WriteOptions(text.ToString());
        FakePlugin plugin = new(_host);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => plugin.Initialize(path), Throws.InvalidOperationException.With.Message.Contains(path));
            Assert.That(_host.Settings, Is.Empty);
        }
    }

    // A tree of 20 levels is deep for a script but well inside what the reader takes, so every level reaches LiveSplit.
    [Test]
    public void Initialize_Settings20Deep_AddsEveryLevel()
    {
        StringBuilder text = new("""{ "settings": { "s0": """);
        for (int i = 1; i < 20; i++)
        {
            text.Append($$"""{ "children": { "s{{i}}": """);
        }

        text.Append("{ }").Append('}', 2 * 19).Append("} }");
        string path = WriteOptions(text.ToString());
        FakePlugin plugin = new(_host);

        plugin.Initialize(path);

        Assert.That(_host.Settings.Select(static setting => setting.Parent), Is.EqualTo(Enumerable.Range(-1, 20).Select(static i => i < 0 ? null : "s" + i)));
    }

    // A key written twice reads its last value, like in System.Text.Json.
    [Test]
    public void Initialize_AKeyTwice_ReadsTheLastValue()
    {
        string path = WriteOptions("""{ "settings": { "boss": { "label": "a" }, "boss": { "label": "b" } } }""");
        FakePlugin plugin = new(_host);

        plugin.Initialize(path);

        Assert.That(_host.Settings.Select(static setting => setting.Label), Is.EqualTo(["b"]));
    }

    // A key written twice in a log file reads its last value too, so only the 2nd path gets the lines.
    [Test]
    public void Initialize_ALogFileKeyTwice_OpensTheLastPath()
    {
        string path = WriteOptions("""{ "logFiles": [ { "path": "a.log", "path": "b.log" } ] }""");
        FakePlugin plugin = new(_host);

        plugin.Initialize(path);
        plugin.Log("hp: 5");
        plugin.Shutdown();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(File.Exists(Path.Combine(_folder, "a.log")), Is.False);
            Assert.That(File.ReadAllText(Path.Combine(_folder, "b.log")), Does.Contain("hp: 5"));
        }
    }

    // A level reads from its number like an enum of System.Text.Json, so 3 is warning and hides an info line.
    [TestCase("3")]
    [TestCase("\"3\"")]
    public void Initialize_ALogLevelAsANumber_ReadsTheLevel(string level)
    {
        string path = WriteOptions($$"""{ "logLevel": {{level}} }""");
        FakePlugin plugin = new(_host);

        plugin.Initialize(path);
        plugin.Log("hp: 5");

        Assert.That(_trace!.Texts, Is.Empty);
    }

    // A colon key and the object it stands for set the same setting.
    [Test]
    public void Initialize_AColonKeyAndTheSameObjectWrittenOut_AddTheSameSettings()
    {
        FakePlugin colon = new(_host);
        colon.Initialize(WriteOptions("""{ "settings:boss": { "label": "Boss", "enabled": false } }"""));
        var fromColon = _host.Settings.ToArray();

        FakeScriptHost host = new() { ScriptPath = _host.ScriptPath };
        FakePlugin written = new(host);
        written.Initialize(WriteOptions("""{ "settings": { "boss": { "label": "Boss", "enabled": false } } }"""));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(fromColon, Is.EqualTo([new Setting("boss", "Boss", null, false, null)]));
            Assert.That(host.Settings, Is.EqualTo(fromColon));
        }
    }

    // A colon key into a value that isn't an object can't set a member of it.
    [TestCase("""{ "gameName:x": "Live" }""")]
    [TestCase("""{ "logLevel:x": "debug" }""")]
    [TestCase("""{ ":gameName": "Live" }""")]
    [TestCase("""{ "gameName:": "Live" }""")]
    [TestCase("""{ "": "Live" }""")]
    public void Initialize_AColonKeyIntoAValue_ThrowsWithTheKey(string text)
    {
        string path = WriteOptions(text);
        FakePlugin plugin = new(_host);

        Assert.That(() => plugin.Initialize(path), Throws.InvalidOperationException.With.Message.Contains(path));
    }

    // Each option has 1 JSON type, so a value of any other type fails with its path and leaves vars alone.
    [TestCase("""{ "gameName": 5 }""", "gameName")]
    [TestCase("""{ "gameName": [ "Live" ] }""", "gameName")]
    [TestCase("""{ "gameName": { } }""", "gameName")]
    [TestCase("""{ "gameName": true }""", "gameName")]
    [TestCase("""{ "logLevel": true }""", "logLevel")]
    [TestCase("""{ "logLevel": [ "debug" ] }""", "logLevel")]
    [TestCase("""{ "logFiles": { } }""", "logFiles")]
    [TestCase("""{ "logFiles": "run.log" }""", "logFiles")]
    [TestCase("""{ "logFiles": [ "run.log" ] }""", "logFiles[0]")]
    [TestCase("""{ "logFiles": [ { "path": 5 } ] }""", "logFiles[0].path")]
    [TestCase("""{ "logFiles": [ { "maxLines": "many" } ] }""", "logFiles[0].maxLines")]
    [TestCase("""{ "logFiles": [ { "maxLines": 1.5 } ] }""", "logFiles[0].maxLines")]
    [TestCase("""{ "logFiles": [ { "maxLines": 1e20 } ] }""", "logFiles[0].maxLines")]
    [TestCase("""{ "logFiles": [ { "maxLines": 2147483648 } ] }""", "logFiles[0].maxLines")]
    [TestCase("""{ "logFiles": [ { "linesToErase": true } ] }""", "logFiles[0].linesToErase")]
    [TestCase("""{ "settings": [ ] }""", "settings")]
    [TestCase("""{ "settings": "boss" }""", "settings")]
    [TestCase("""{ "settings": { "boss": "Boss" } }""", "settings.boss")]
    [TestCase("""{ "settings": { "boss": { "enabled": "yes" } } }""", "settings.boss.enabled")]
    [TestCase("""{ "settings": { "boss": { "label": 5 } } }""", "settings.boss.label")]
    [TestCase("""{ "settings": { "boss": { "children": [ ] } } }""", "settings.boss.children")]
    [TestCase("""{ "versions": { } }""", "versions")]
    [TestCase("""{ "versions": [ "1.0" ] }""", "versions[0]")]
    [TestCase("""{ "versions": [ { "version": 1, "memorySize": 1 } ] }""", "versions[0].version")]
    [TestCase("""{ "versions": [ { "version": "1.0", "hash": 5 } ] }""", "versions[0].hash")]
    [TestCase("""{ "versions": [ { "version": "1.0", "memorySize": "many" } ] }""", "versions[0].memorySize")]
    [TestCase("""{ "versions": [ { "version": "1.0", "memorySize": 1.5 } ] }""", "versions[0].memorySize")]
    [TestCase("""{ "engineBackend": 5.5 }""", "engineBackend")]
    [TestCase("""{ "engineVersion": { } }""", "engineVersion")]
    public void Initialize_AValueOfTheWrongType_ThrowsWithThePath(string text, string option)
    {
        string path = WriteOptions(text);
        FakePlugin plugin = new(_host);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => plugin.Initialize(path), Throws.InvalidOperationException.With.Message.Contains(path).And.Message.Contains($"'{option}'"));
            Assert.That(_host.Vars, Is.Empty);
            Assert.That(Directory.GetFiles(_folder), Is.EqualTo([path]));
        }
    }

    // A null game name or log file path reads like a missing key, so the game name comes from the script file.
    [Test]
    public void Initialize_NullGameNameAndLogFilePath_UseTheDefaults()
    {
        string path = WriteOptions("""{ "gameName": null, "logFiles": [ { "path": null, "logLevel": null } ] }""");
        FakePlugin plugin = new(_host);

        plugin.Initialize(path);
        plugin.Log("hp: 5");
        plugin.Shutdown();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_trace!.Texts, Is.EqualTo(["[info] [Game] hp: 5"]));
            Assert.That(File.ReadAllText(Path.Combine(_folder, "Game.log")), Does.Contain("[info] [Game] hp: 5"));
        }
    }

    // A null label and tool tip read like missing keys, so the label is the id.
    [Test]
    public void Initialize_ANullLabelAndToolTip_UsesTheId()
    {
        string path = WriteOptions("""{ "settings": { "boss": { "label": null, "toolTip": null } } }""");
        FakePlugin plugin = new(_host);

        plugin.Initialize(path);

        Assert.That(_host.Settings, Is.EqualTo([new Setting("boss", "boss", null, true, null)]));
    }

    // A null version name, a null count or a null choice of the engine part isn't a value the option takes.
    [TestCase("""{ "versions": [ { "version": null, "memorySize": 1 } ] }""", "versions[0].version")]
    [TestCase("""{ "logFiles": [ { "maxLines": null } ] }""", "logFiles[0].maxLines")]
    [TestCase("""{ "settings": { "boss": { "enabled": null } } }""", "settings.boss.enabled")]
    [TestCase("""{ "engineBackend": null }""", "engineBackend")]
    public void Initialize_ANullThatTheOptionDoesntTake_ThrowsWithThePath(string text, string option)
    {
        string path = WriteOptions(text);
        FakePlugin plugin = new(_host);

        Assert.That(() => plugin.Initialize(path), Throws.InvalidOperationException.With.Message.Contains($"'{option}'"));
    }

    // Every nested object refuses a key it doesn't have, so a typo deep in the file fails in startup {}.
    [TestCase("""{ "logFiles": [ { "pth": "run.log" } ] }""", "logFiles[0].pth")]
    [TestCase("""{ "versions": [ { "version": "1.0", "memorySize": 1, "hsh": "" } ] }""", "versions[0].hsh")]
    [TestCase("""{ "settings": { "boss": { "children": { "mini": { "tooltip": "x" } } } } }""", "settings.boss.children.mini.tooltip")]
    public void Initialize_AnUnknownKeyDeepInTheFile_ThrowsWithThePath(string text, string key)
    {
        string path = WriteOptions(text);
        FakePlugin plugin = new(_host);

        Assert.That(() => plugin.Initialize(path), Throws.InvalidOperationException.With.Message.Contains($"'{key}'"));
    }

    // A level is a name in any case, with or without blanks around it. An empty name isn't a level.
    [TestCase("\"WARNING\"", true)]
    [TestCase("\"wArNiNg\"", true)]
    [TestCase("\" warning\"", true)]
    [TestCase("\"warning \"", true)]
    [TestCase("\"\"", false)]
    public void Initialize_ALogLevelInAnotherForm_ReadsTheNameOrThrows(string level, bool valid)
    {
        string path = WriteOptions($$"""{ "logLevel": {{level}} }""");
        FakePlugin plugin = new(_host);

        if (valid)
        {
            plugin.Initialize(path);
            plugin.Log("hp: 5");
            Assert.That(_trace!.Texts, Is.Empty);
        }
        else
        {
            Assert.That(() => plugin.Initialize(path), Throws.InvalidOperationException.With.Message.Contains("'logLevel'"));
        }
    }

    // Counts that the file sink refuses fail in startup {} as an error of the log file, like the LogToFile call.
    [TestCase(0, 0)]
    [TestCase(-1, 1)]
    [TestCase(10, 0)]
    [TestCase(10, -1)]
    [TestCase(10, 11)]
    public void Initialize_LogFileCountsThatTheFileSinkRefuses_ThrowsWithTheLogFile(int maxLines, int linesToErase)
    {
        string path = WriteOptions($$"""{ "logFiles": [ { "path": "run.log", "maxLines": {{maxLines}}, "linesToErase": {{linesToErase}} } ] }""");
        FakePlugin plugin = new(_host);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                () => plugin.Initialize(path),
                Throws.InvalidOperationException.With.Message.StartsWith($"Can't open the log file {Path.Combine(_folder, "run.log")}."));
            Assert.That(File.Exists(Path.Combine(_folder, "run.log")), Is.False);
            Assert.That(_host.Vars, Is.Empty);
        }
    }

    // The plugin passes the counts to the file sink as they are, up to int.MaxValue.
    [TestCase(1, 1)]
    [TestCase(4096, 512)]
    [TestCase(int.MaxValue, int.MaxValue)]
    public void Initialize_LogFileCountsThatTheFileSinkTakes_OpensTheFile(int maxLines, int linesToErase)
    {
        string path = WriteOptions($$"""{ "logFiles": [ { "path": "run.log", "maxLines": {{maxLines}}, "linesToErase": {{linesToErase}} } ] }""");
        FakePlugin plugin = new(_host);

        plugin.Initialize(path);
        plugin.Log("hp: 5");
        plugin.Shutdown();

        Assert.That(File.ReadAllText(Path.Combine(_folder, "run.log")), Does.Contain("[info] [Game] hp: 5"));
    }

    // A version with only a hash or only a memory size is enough. A version without the version key fails with its position.
    [TestCase("""{ "versions": [ { "version": "1.0", "hash": "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef" } ] }""", null)]
    [TestCase("""{ "versions": [ { "version": "1.0", "memorySize": 4096 } ] }""", null)]
    [TestCase("""{ "versions": [ { "hash": "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef" } ] }""", "'versions[0].version' is required.")]
    [TestCase("""{ "versions": [ { } ] }""", "'versions[0]")]
    [TestCase("""{ "versions": [ { "version": "1.0", "memorySize": 1 }, { "version": "2.0" } ] }""", "'versions[1]' requires one of hash, memorySize.")]
    public void Initialize_VersionEntriesWithSomeKeysMissing_PassOrThrowWithThePosition(string text, string? message)
    {
        string path = WriteOptions(text);
        FakePlugin plugin = new(_host);

        if (message is null)
        {
            Assert.That(() => plugin.Initialize(path), Throws.Nothing);
        }
        else
        {
            Assert.That(() => plugin.Initialize(path), Throws.InvalidOperationException.With.Message.Contains(message));
        }
    }

    // A file that fails after a file that worked doesn't change the options of the 1st, which only Initialize sets.
    [Test]
    public void Initialize_ABadFileAfterAGoodObject_ThrowsAndKeepsTheFirstOptions()
    {
        FakePlugin plugin = new(_host);
        string path = WriteOptions("""{ "gameName": 5 }""");

        Assert.That(() => plugin.Initialize(path), Throws.InvalidOperationException);
        plugin.Initialize(new { gameName = "Live", engineVersion = "4.27" });
        plugin.Log("hp: 5");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plugin.EngineOptions.Value.EngineVersion, Is.EqualTo("4.27"));
            Assert.That(_trace!.Texts, Is.EqualTo(["[info] [Live] hp: 5"]));
        }
    }

    // A object that refers to itself can't be written as JSON, so Initialize fails with the source.
    [Test]
    public void Initialize_AnObjectThatRefersToItself_ThrowsWithTheSource()
    {
        Dictionary<string, object?> options = [];
        options["settings"] = options;
        FakePlugin plugin = new(_host);

        Assert.That(() => plugin.Initialize(options), Throws.InvalidOperationException.With.Message.Contains("Initialize() object"));
    }

    // A dictionary with keys that aren't text still serializes to an object with text keys, which the reader checks.
    [Test]
    public void Initialize_ADictionaryWithNumberKeys_ThrowsWithTheKey()
    {
        FakePlugin plugin = new(_host);

        Assert.That(
            () => plugin.Initialize(new Dictionary<int, object> { { 5, "Live" } }),
            Throws.InvalidOperationException.With.Message.Contains("""'["5"]' isn't an option."""));
    }

    // Initialize fails with the source for an anonymous object with 2 members that only differ in letter case, because the serializer throws for it.
    [Test]
    public void Initialize_AnObjectWith2MembersFor1Key_ThrowsWithTheSource()
    {
        FakePlugin plugin = new(_host);

        Assert.That(
            () => plugin.Initialize(new { GameName = "Live", gameName = "Other" }),
            Throws.InvalidOperationException.With.Message.Contains("Initialize() object").And.Message.Contains("'GameName'"));
    }

    // 2 keys of a dictionary that only differ in letter case set 1 option, and the last key wins like a repeated key.
    [Test]
    public void Initialize_ADictionaryWith2KeysFor1Option_TakesTheLastKey()
    {
        FakePlugin plugin = new(_host);

        plugin.Initialize(new Dictionary<string, object> { { "GameName", "Live" }, { "gameName", "Other" } });
        plugin.Log("hp: 5");

        Assert.That(_trace!.Texts, Is.EqualTo(["[info] [Other] hp: 5"]));
    }

    // An options file keeps exact keys, so a key in PascalCase isn't an option there.
    [Test]
    public void Initialize_AFileWithAPascalCaseKey_ThrowsWithTheKey()
    {
        string path = WriteOptions("""{ "GameName": "Live" }""");
        FakePlugin plugin = new(_host);

        Assert.That(() => plugin.Initialize(path), Throws.InvalidOperationException.With.Message.Contains("'GameName' isn't an option."));
    }

    // An array and a string serialize to JSON that isn't an object, so the message has the type.
    [Test]
    public void Initialize_AnArrayOrAString_ThrowsWithTheType()
    {
        FakePlugin plugin = new(_host);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => plugin.Initialize(_numbers), Throws.InvalidOperationException.With.Message.Contains("Int32[]"));
            Assert.That(() => plugin.Initialize(new StringBuilder("x")), Throws.InvalidOperationException);
        }
    }

    // The same options type twice would split every option of the type in 2.
    [Test]
    public void Initialize_TheSameTypeTwice_Throws()
    {
        TwicePlugin plugin = new(_host);

        Assert.That(() => plugin.Initialize(), Throws.InvalidOperationException.With.Message.Contains(nameof(FakeEngineOptions)));
    }

    // The keys of a file match by exact case, so a key that differs only in case is another option of another part.
    [Test]
    public void AddOptions_AKeyThatDiffersOnlyInCase_ReadsBothKeys()
    {
        CasePlugin plugin = new(_host);

        plugin.Initialize(WriteOptions("""{ "gameName": "Live", "gamename": "other" }"""));
        plugin.Log("hp: 5");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plugin.Options.Value.Gamename, Is.EqualTo("other"));
            Assert.That(_trace!.Texts, Is.EqualTo(["[info] [Live] hp: 5"]));
        }
    }

    // An options type without any option adds nothing to the file, so the defaults and the schema still work.
    [Test]
    public void AddOptions_ATypeWithoutOptions_ReadsAndRendersTheOtherParts()
    {
        EmptyPartPlugin plugin = new(_host);

        using var schema = JsonDocument.Parse(plugin.RenderOptionsSchema());
        plugin.Initialize(new { gameName = "Live" });
        plugin.Log("hp: 5");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(schema.RootElement.GetProperty("properties").TryGetProperty("gameName", out _), Is.True);
            Assert.That(_trace!.Texts, Is.EqualTo(["[info] [Live] hp: 5"]));
        }
    }

    // Every part reaches the schema and the schema is the same text on every render.
    [Test]
    public void RenderOptionsSchema_TwiceWithAnEnginePart_RendersTheSameTextWithEveryKey()
    {
        FakePlugin plugin = new(_host);

        string first = plugin.RenderOptionsSchema();
        string second = plugin.RenderOptionsSchema();
        using var schema = JsonDocument.Parse(first);
        string[] keys = [.. schema.RootElement.GetProperty("properties").EnumerateObject().Select(static property => property.Name)];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(second, Is.EqualTo(first));
            Assert.That(keys, Is.SupersetOf(["$schema", "gameName", "logFiles", "logLevel", "settings", "versions", "engineBackend", "engineVersion"]));
        }
    }

    private string WriteOptions(string text)
    {
        string path = Path.Combine(_folder, "game.jsonc");
        File.WriteAllText(path, text);

        return path;
    }
}

file sealed class TwicePlugin : PluginBase
{
    public TwicePlugin(FakeScriptHost scriptHost)
        : base(scriptHost)
    {
        _ = AddOptions<FakeEngineOptions>();
        _ = AddOptions<FakeEngineOptions>();
    }
}

file sealed class CasePlugin : PluginBase
{
    public CasePlugin(FakeScriptHost scriptHost)
        : base(scriptHost)
    {
        Options = AddOptions<CaseOptions>();
    }

    public OptionsPart<CaseOptions> Options { get; }
}

file sealed class CaseOptions
{
    public string? Gamename { get; set; }
}

file sealed class EmptyPartPlugin : PluginBase
{
    public EmptyPartPlugin(FakeScriptHost scriptHost)
        : base(scriptHost)
    {
        _ = AddOptions<EmptyOptions>();
    }
}

file sealed class EmptyOptions;
