using AslHelp.Plugins.Tests;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;

namespace AslHelp.Plugins.Unreal.Tests;

public sealed class PluginTests
{
    private const string Version = "4.19.2";

    private readonly List<Process> _processes = [];

    private string _folder = "";
    private FakeScriptHost _host = new();
    private Plugin? _plugin;
    private TraceRecorder? _trace;

    private static string Key => Environment.Is64BitProcess ? "win-x64-shipping" : "win-x86-shipping";

    [SetUp]
    public void SetUp()
    {
        _folder = Path.Combine(Path.GetTempPath(), "AslHelp.Plugins.Unreal.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
        _host = new() { Game = CurrentProcess(), ScriptPath = Path.Combine(_folder, "Game.asl") };
        _plugin = new(_host);
        _trace = new();
    }

    [TearDown]
    public void TearDown()
    {
        _plugin?.Shutdown();
        _trace?.Dispose();

        foreach (var process in _processes)
        {
            process.Dispose();
        }

        _processes.Clear();
        Directory.Delete(_folder, recursive: true);
    }

    // The test host stamps its own version, so detection fails with the module and the hint to pass the version.
    [Test]
    public void Unreal_AProcessWithoutAnEngineStamp_ThrowsWithTheModule()
    {
        _plugin!.Initialize();

        Assert.That(
            () => _plugin!.Unreal,
            Throws.InvalidOperationException.With.Message.EqualTo(
                $"{MainModuleName()} doesn't have an engine version stamp. Pass the version, like 4.27.2."));
    }

    // version picks a shipped document, which doesn't fit the test host, so the message has the global and the executable.
    [Test]
    public void Unreal_AVersionOptionOnAProcessWithoutTheEngine_ThrowsWithTheGlobalAndTheExecutable()
    {
        _plugin!.Initialize(new { unreal = new { version = Version } });

        Assert.That(() => _plugin!.Unreal, Throws.InvalidOperationException.With.Message.StartsWith("Can't find NameTable in "));
    }

    // No document lists the minor 4.28, so the catalog takes 4.27.2 as the nearest lower version and the warning goes to the log once per process.
    [Test]
    public void Unreal_AProfileOfALowerMinor_LogsTheVersionThePlatformTheProfileAndTheWarning()
    {
        _plugin!.Initialize(new { unreal = new { version = "4.28.0" } });

        for (int i = 0; i < 129; i++)
        {
            Assert.That(() => _plugin!.Unreal, Throws.InvalidOperationException);
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(UnrealLines(TraceEventType.Information, "unreal version: "), Is.EqualTo(["unreal version: 4.28.0"]));
            Assert.That(UnrealLines(TraceEventType.Information, "unreal platform: "), Is.EqualTo([$"unreal platform: {Key}"]));
            Assert.That(
                UnrealLines(TraceEventType.Information, "unreal profile: "),
                Is.EqualTo([$"unreal profile: Profiles/unreal4-4.26.2-{Key}.json"]));
            Assert.That(
                UnrealLines(TraceEventType.Warning, "unreal profile warning: "),
                Is.EqualTo([$"unreal profile warning: No profile lists unreal4 4.28.0 {Key}. Using 4.27.2, the nearest lower version."]));
        }
    }

    // A relative path starts in the folder of the script, so the message shows where the plugin looked.
    [Test]
    public void Unreal_AProfilesFileThatIsMissing_ThrowsWithTheFullPath()
    {
        InitializeUnreal(version: null, Path.Combine("profiles", "game.json"));

        Assert.That(
            () => _plugin!.Unreal,
            Throws.InvalidOperationException.With.Message.StartsWith($"Can't read the profile {Path.Combine(_folder, "profiles", "game.json")}."));
    }

    // The library refuses the document, so the message has the path and the reason of the parser.
    [Test]
    public void Unreal_AProfilesFileThatIsntJson_ThrowsWithThePathAndTheReason()
    {
        string path = Path.Combine(_folder, "game.json");
        File.WriteAllText(path, "not json");
        InitializeUnreal(version: null, "game.json");

        Assert.That(
            () => _plugin!.Unreal,
            Throws.InvalidOperationException.With.Message.StartsWith($"Can't read the profile {path}.").And.Message.Contains("isn't valid"));
    }

    // .NET Framework refuses a | in a path with an ArgumentException, which the plugin turns into the profile message.
    [Test]
    public void Unreal_AProfilesPathWithAnInvalidCharacter_ThrowsWithThePath()
    {
        InitializeUnreal(version: null, "game|1.json");

        Assert.That(() => _plugin!.Unreal, Throws.InvalidOperationException.With.Message.StartsWith("Can't read the profile game|1.json."));
    }

    // The plugin doesn't keep a failed load, so a script author can fix the file while LiveSplit runs init {} again.
    [Test]
    public void Unreal_AProfilesFileAddedAfterAFailure_LoadsOnTheNextTry()
    {
        string path = Path.Combine(_folder, "game.json");
        InitializeUnreal(Version, "game.json");

        var missing = Assert.Throws<InvalidOperationException>(() => _ = _plugin!.Unreal);
        File.Copy(ProfilePath(), path);
        InvalidOperationException? attach = null;
        for (int i = 0; i < 64; i++)
        {
            attach = Assert.Throws<InvalidOperationException>(() => _ = _plugin!.Unreal);
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(missing?.Message, Does.StartWith("Can't read the profile"));
            Assert.That(attach?.Message, Does.Not.StartWith("Can't read the profile"));
            Assert.That(_trace!.Texts, Has.One.EndsWith("unreal profile: " + path));
        }
    }

    // LiveSplit runs init {} again on every tick, so 3 tries with the same reason get 1 line and the pick gets logged once.
    [Test]
    public void Unreal_AttachFailsOnEveryInit_LogsTheReasonOnce()
    {
        _plugin!.Initialize(new { unreal = new { version = Version } });

        for (int i = 0; i < 129; i++)
        {
            Assert.That(() => _plugin!.Unreal, Throws.InvalidOperationException);
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_trace!.Texts, Has.One.Contains("unreal attach: "));
            Assert.That(_trace.Texts, Has.One.Contains("unreal profile: "));
        }
    }

    // A new process logs its reason and its pick again, even when they're the same text.
    [Test]
    public void Unreal_AttachFailsOnANewProcess_LogsTheReasonAgain()
    {
        _plugin!.Initialize(new { unreal = new { version = Version } });

        Assert.That(() => _plugin!.Unreal, Throws.InvalidOperationException);
        _host.Game = CurrentProcess();
        Assert.That(() => _plugin!.Unreal, Throws.InvalidOperationException);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_trace!.Texts.Count(static line => line.Contains("unreal attach: ")), Is.EqualTo(2));
            Assert.That(_trace.Texts.Count(static line => line.Contains("unreal profile: ")), Is.EqualTo(2));
        }
    }

    // A name 0 that doesn't read yet fails as not ready, so the plugin attaches again on the next use and not 64 uses later.
    [Test]
    public void Unreal_ANameTableThatDoesntReadYet_AttachesAgainOnTheNextUse()
    {
        string profile = Path.Combine(_folder, "not-ready.json");
        File.WriteAllText(profile, NotReadyProfile());
        _plugin!.Initialize(new { logLevel = "debug", unreal = new { version = Version, profiles = new[] { profile } } });

        for (int i = 0; i < 2; i++)
        {
            Assert.That(() => _plugin!.Unreal, Throws.InvalidOperationException.With.Message.StartsWith("Name 0 doesn't read yet."));
        }

        Assert.That(_trace!.Texts.Count(static line => line.Contains("global located: NameTable: ")), Is.EqualTo(2));
    }

    // An empty file and a document that isn't an object both fail as the profile message with the path, not as a raw parser error.
    [TestCase("")]
    [TestCase("[]")]
    [TestCase("null")]
    [TestCase("42")]
    public void Unreal_AProfilesFileThatIsntAnObject_ThrowsWithThePath(string json)
    {
        string path = Path.Combine(_folder, "game.json");
        File.WriteAllText(path, json);
        InitializeUnreal(version: null, "game.json");

        Assert.That(() => _plugin!.Unreal, Throws.InvalidOperationException.With.Message.StartsWith($"Can't read the profile {path}."));
    }

    // An editor can keep the file open without sharing, so the read fails with the path and the reason of Windows.
    [Test]
    public void Unreal_AProfilesFileThatIsLocked_ThrowsWithThePath()
    {
        string path = Path.Combine(_folder, "game.json");
        File.Copy(ProfilePath(), path);
        InitializeUnreal(version: null, "game.json");

        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.That(() => _plugin!.Unreal, Throws.InvalidOperationException.With.Message.StartsWith($"Can't read the profile {path}."));
        }
    }

    // Notepad saves UTF-8 with a BOM and script folders can have any letters, so both still load.
    [Test]
    public void Unreal_AProfilesFileWithABomInAUnicodeFolder_Loads()
    {
        string folder = Path.Combine(_folder, "Spiel ü 日本");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "game.json");
        File.WriteAllText(path, File.ReadAllText(ProfilePath()), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        InitializeUnreal(Version, Path.Combine("Spiel ü 日本", "game.json"));

        var exception = Assert.Throws<InvalidOperationException>(() => _ = _plugin!.Unreal);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception?.Message, Does.Not.StartWith("Can't read the profile"));
            Assert.That(_trace!.Texts, Has.One.EndsWith("unreal profile: " + path));
        }
    }

    // The plugin resolves .. in the option, so the message shows the folder it looked in.
    [Test]
    public void Unreal_AProfilesPathWithAParentFolder_ThrowsWithTheResolvedPath()
    {
        InitializeUnreal(version: null, Path.Combine("..", "profiles", "game.json"));

        Assert.That(
            () => _plugin!.Unreal,
            Throws.InvalidOperationException.With.Message.StartsWith(
                $"Can't read the profile {Path.Combine(Path.GetDirectoryName(_folder)!, "profiles", "game.json")}."));
    }

    // A path past MAX_PATH throws PathTooLongException or doesn't exist. Both read as the profile message.
    [Test]
    public void Unreal_AProfilesPathPastMaxPath_ThrowsAProfileMessage()
    {
        InitializeUnreal(version: null, new string('a', 1000) + ".json");

        Assert.That(() => _plugin!.Unreal, Throws.InvalidOperationException.With.Message.StartsWith("Can't read the profile "));
    }

    // The plugin reads the files again for a new process, so a script author can change a document between 2 runs of the game.
    [Test]
    public void Unreal_AProfilesFileDeletedAfterItLoaded_FailsForANewProcess()
    {
        string path = Path.Combine(_folder, "game.json");
        File.Copy(ProfilePath(), path);
        InitializeUnreal(Version, "game.json");

        var loaded = Assert.Throws<InvalidOperationException>(() => _ = _plugin!.Unreal);
        File.Delete(path);
        _host.Game = CurrentProcess();
        var deleted = Assert.Throws<InvalidOperationException>(() => _ = _plugin!.Unreal);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(loaded?.Message, Does.Not.StartWith("Can't read the profile"));
            Assert.That(deleted?.Message, Does.StartWith($"Can't read the profile {path}."));
        }
    }

    private static string ProfilePath()
    {
        return Path.Combine(TestContext.CurrentContext.TestDirectory, "profile.json");
    }

    // Start the name table and the object array at the base of the executable, whose 1st 8 bytes don't point at readable memory.
    private static string NotReadyProfile()
    {
        var document = JsonNode.Parse(File.ReadAllText(ProfilePath()))!;
        var globals = document["globals"]!;

        foreach (string global in new[] { "NameTable", "GUObjectArray" })
        {
            globals[global] = new JsonObject { ["4.18.3"] = new JsonArray(new JsonObject { ["offset"] = 0 }) };
        }

        return document.ToJsonString();
    }

    private static string MainModuleName()
    {
        using var process = Process.GetCurrentProcess();

        return process.MainModule.ModuleName;
    }

    private Process CurrentProcess()
    {
        var process = Process.GetCurrentProcess();
        _processes.Add(process);

        return process;
    }

    private void InitializeUnreal(string? version, params string[] profiles)
    {
        _plugin!.Initialize(new { unreal = new { version, profiles } });
    }

    // Cut the level and the game name, so a test compares the text of the plugin.
    private string[] UnrealLines(TraceEventType type, string label)
    {
        return
        [
            .. _trace!.Lines
                .Where(line => line.Type == type && line.Line.Contains(label))
                .Select(line => line.Line.Substring(line.Line.IndexOf(label, StringComparison.Ordinal))),
        ];
    }
}
