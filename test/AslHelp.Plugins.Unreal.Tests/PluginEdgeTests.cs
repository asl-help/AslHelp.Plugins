using AslHelp.Plugins.Tests;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace AslHelp.Plugins.Unreal.Tests;

// Feed the unreal options hostile values and attach to the test process, which doesn't have an engine.
public sealed class PluginEdgeTests
{
    private static readonly string[] _gameProfile = ["game.json"];

    private readonly List<Process> _processes = [];

    private string _folder = "";
    private FakeScriptHost _host = new();
    private Plugin? _plugin;
    private TraceRecorder? _trace;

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

    // A version needs a major of 3 or 4 up to 1999, a minor and no number past int.MaxValue, so every other form fails
    // in startup {} with the text.
    [TestCase("3")]
    [TestCase("3.")]
    [TestCase("3.x")]
    [TestCase("4")]
    [TestCase("4.")]
    [TestCase("2.0")]
    [TestCase("0.1")]
    [TestCase("2000.1")]
    [TestCase("99999999999.1")]
    [TestCase("4.99999999999")]
    [TestCase("")]
    public void Initialize_AVersionInAWrongForm_ThrowsWithTheText(string version)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                () => _plugin!.Initialize(new { unreal = new { version } }),
                Throws.InvalidOperationException.With.Message.Contains($"'{version}' isn't an Unreal Engine version"));
            Assert.That(_host.Vars, Is.Empty);
        }
    }

    // unreal.version accepts what UnrealTarget.ParseVersion reads, which reads every run of digits as 1 part and skips the text
    // between them, so these pass like the version their digits spell.
    [TestCase("4.27.2.1")]
    [TestCase("5.0")]
    [TestCase("1999.1")]
    [TestCase("3.0")]
    [TestCase("4..27")]
    [TestCase("4.27.x")]
    [TestCase("-4.27")]
    [TestCase("4.-1")]
    [TestCase(" 4.27")]
    [TestCase("4.27 ")]
    [TestCase("v4.27")]
    public void Initialize_AVersionThatParseVersionReads_Passes(string version)
    {
        Assert.That(() => _plugin!.Initialize(new { unreal = new { version } }), Throws.Nothing);
    }

    // A file sets the version as text only, so a number fails with the option.
    [TestCase("""{ "unreal": { "version": 4.27 } }""")]
    [TestCase("""{ "unreal:version": 4 }""")]
    public void Initialize_AVersionAsANumber_ThrowsWithTheOption(string text)
    {
        string path = WriteOptions(text);

        Assert.That(() => _plugin!.Initialize(path), Throws.InvalidOperationException.With.Message.Contains("'unreal.version'"));
    }

    // A key inside unreal that isn't an option fails with the key, in the object and as a colon key.
    [TestCase("""{ "unreal": { "speed": 1 } }""")]
    [TestCase("""{ "unreal:speed": 1 }""")]
    public void Initialize_AnUnknownUnrealKey_ThrowsWithTheKey(string text)
    {
        string path = WriteOptions(text);

        Assert.That(() => _plugin!.Initialize(path), Throws.InvalidOperationException.With.Message.Contains("'unreal.speed' isn't an option"));
    }

    // A null unreal object and null options inside it read like missing keys, so the attach reads the version from the executable.
    [TestCase("""{ "unreal": null }""")]
    [TestCase("""{ "unreal": { "version": null, "configuration": null, "profiles": null } }""")]
    public void Initialize_NullUnrealOptions_UseTheDefaults(string text)
    {
        _plugin!.Initialize(WriteOptions(text));

        Assert.That(() => _plugin.Unreal, Throws.InvalidOperationException.With.Message.EndsWith("doesn't have an engine version stamp. Pass the version, like 4.27.2."));
    }

    // The configuration reads from its number or from a name with blanks around it, like an enum of System.Text.Json.
    [TestCase("""{ "unreal": { "configuration": 0 } }""")]
    [TestCase("""{ "unreal": { "configuration": " shipping " } }""")]
    public void Initialize_AConfigurationAsANumberOrAPaddedName_ReadsIt(string text)
    {
        string path = WriteOptions(text);

        Assert.That(() => _plugin!.Initialize(path), Throws.Nothing);
    }

    // The configuration is a name or its number, so an empty name fails with the option.
    [Test]
    public void Initialize_AnEmptyConfiguration_ThrowsWithTheOption()
    {
        string path = WriteOptions("""{ "unreal": { "configuration": "" } }""");

        Assert.That(() => _plugin!.Initialize(path), Throws.InvalidOperationException.With.Message.Contains("'unreal.configuration'"));
    }

    // A UDK version picks a document of unreal3, which doesn't fit the test process, so the attach fails after the pick.
    [Test]
    public void Unreal_AUdkVersionWithADocument_LogsTheVersionAndTheDocument()
    {
        _plugin!.Initialize(new { unreal = new { version = "3.7258" } });

        Assert.That(() => _plugin.Unreal, Throws.InvalidOperationException);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_trace!.Texts, Has.One.EndsWith("unreal version: 3.7258"));
            Assert.That(_trace.Texts, Has.One.Contains("unreal profile: Profiles/unreal3-"));
        }
    }

    // No document lists a UDK build below every shipped build, so the attach fails with the version and doesn't log a pick.
    [Test]
    public void Unreal_AUdkVersionBelowEveryDocument_ThrowsWithTheVersion()
    {
        _plugin!.Initialize(new { unreal = new { version = "3.1" } });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => _plugin.Unreal, Throws.InvalidOperationException.With.Message.Contains("3.1"));
            Assert.That(_trace!.Texts, Has.None.Contains("unreal profile: "));
        }
    }

    // A UDK build above every document takes the nearest lower one and the warning goes to the log once for 129 uses.
    [Test]
    public void Unreal_AUdkVersionAboveEveryDocument_LogsTheWarningOnce()
    {
        _plugin!.Initialize(new { unreal = new { version = "3.99999" } });

        for (int i = 0; i < 129; i++)
        {
            Assert.That(() => _plugin.Unreal, Throws.InvalidOperationException);
        }

        Assert.That(_trace!.Lines.Count(static line => line.Type == TraceEventType.Warning && line.Line.Contains("unreal profile warning: ")), Is.EqualTo(1));
    }

    // A folder isn't a document, so the attach fails with the profile message and the path.
    [Test]
    public void Unreal_AProfilesEntryThatIsAFolder_ThrowsWithThePath()
    {
        string path = Path.Combine(_folder, "game.json");
        Directory.CreateDirectory(path);
        _plugin!.Initialize(new { unreal = new { version = "4.19.2", profiles = _gameProfile } });

        Assert.That(() => _plugin.Unreal, Throws.InvalidOperationException.With.Message.StartsWith($"Can't read the profile {path}."));
    }

    // A document of another engine doesn't load into the catalog of Unreal Engine, so the attach fails with the profile message.
    [TestCase("unity")]
    [TestCase("")]
    public void Unreal_AProfilesFileOfAnotherEngine_ThrowsWithThePath(string engine)
    {
        string path = Path.Combine(_folder, "game.json");
        File.WriteAllText(path, File.ReadAllText(ProfilePath()).Replace("\"engine\": \"unreal4\"", $"\"engine\": \"{engine}\""));
        _plugin!.Initialize(new { unreal = new { version = "4.19.2", profiles = _gameProfile } });

        Assert.That(() => _plugin.Unreal, Throws.InvalidOperationException.With.Message.StartsWith($"Can't read the profile {path}."));
    }

    // The same failure on every use logs its reason once, also after 1000 uses of not ready and other failures.
    [Test]
    public void Unreal_1000UsesThatFail_LogTheAttachReasonOnce()
    {
        _plugin!.Initialize(new { unreal = new { version = "4.19.2" } });

        for (int i = 0; i < 1000; i++)
        {
            Assert.That(() => _plugin.Unreal, Throws.InvalidOperationException);
        }

        Assert.That(_trace!.Texts.Count(static line => line.Contains("unreal attach: ")), Is.EqualTo(1));
    }

    private static string ProfilePath()
    {
        return Path.Combine(TestContext.CurrentContext.TestDirectory, "profile.json");
    }

    private Process CurrentProcess()
    {
        var process = Process.GetCurrentProcess();
        _processes.Add(process);

        return process;
    }

    private string WriteOptions(string text)
    {
        string path = Path.Combine(_folder, "game.jsonc");
        File.WriteAllText(path, text);

        return path;
    }
}
