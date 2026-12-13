using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace AslHelp.Plugins.Tests;

// Detect versions of the test process, which the plugin opens like a game.
public sealed class PluginBaseVersionTests
{
    private string _folder = "";
    private Process? _game;
    private FakeScriptHost _host = new();
    private FakePlugin? _plugin;
    private TraceRecorder? _trace;

    [SetUp]
    public void SetUp()
    {
        _folder = Path.Combine(Path.GetTempPath(), "AslHelp.Plugins.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
        _game = Process.GetCurrentProcess();
        _host = new() { Game = _game, ScriptPath = Path.Combine(_folder, "Game.asl") };
        _trace = new();
    }

    [TearDown]
    public void TearDown()
    {
        _plugin?.Shutdown();
        _trace?.Dispose();
        _game?.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    // A hash matches ignoring case and the result gets logged once for 2 reads.
    [Test]
    public void Version_AHashThatMatches_ReturnsTheNameAndLogsIt()
    {
        var plugin = Initialize(new { version = "1.0", hash = HashOf(_game!.MainModule.FileName).ToUpperInvariant() });

        string first = plugin.Version;
        string second = plugin.Version;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first, Is.EqualTo("1.0"));
            Assert.That(second, Is.EqualTo("1.0"));
            Assert.That(_trace!.Texts, Is.EqualTo(["[info] [asl-help] version: 1.0"]));
        }
    }

    // A version can set only the memory size, like a script that compares ModuleMemorySize.
    [Test]
    public void Version_AMemorySizeThatMatches_ReturnsTheName()
    {
        var plugin = Initialize(new { version = "1.0", memorySize = _game!.MainModule.ModuleMemorySize });

        Assert.That(plugin.Version, Is.EqualTo("1.0"));
    }

    // Every check of a version has to match, so a wrong size skips a version with the right hash.
    [Test]
    public void Version_HashMatchesButSizeDoesNot_SkipsTheEntry()
    {
        var plugin = Initialize(new { version = "1.0", hash = HashOf(_game!.MainModule.FileName), memorySize = 1 });

        Assert.That(plugin.Version, Is.Empty);
    }

    // The 1st version of the file wins even when its name sorts after the next one.
    [Test]
    public void Version_TwoMatchingEntries_ReturnsTheFirstOfTheFile()
    {
        int size = _game!.MainModule.ModuleMemorySize;
        File.WriteAllText(Path.Combine(_folder, "game.jsonc"), $$"""
            {
                "versions": [
                    { "version": "1.1", "memorySize": {{size}} },
                    { "version": "1.0", "memorySize": {{size}} },
                ],
            }
            """);
        _plugin = new(_host);
        _plugin.Initialize("game.jsonc");

        Assert.That(_plugin.Version, Is.EqualTo("1.1"));
    }

    // A version of a module that isn't loaded doesn't match, so the plugin checks the next version.
    [Test]
    public void Version_AModuleThatIsNotLoaded_SkipsTheEntry()
    {
        int size = _game!.MainModule.ModuleMemorySize;
        var plugin = Initialize(
            new { version = "1.0", memorySize = size, module = "missing.dll" },
            new { version = "1.1", memorySize = size });

        Assert.That(plugin.Version, Is.EqualTo("1.1"));
    }

    // 2 builds of 1 version, like Steam and GOG, have the same name, so the 2nd entry of a name still matches.
    [Test]
    public void Version_TwoEntriesWithTheSameName_MatchesTheSecond()
    {
        var plugin = Initialize(
            new { version = "1.0", hash = new string('0', 64) },
            new { version = "1.0", hash = HashOf(_game!.MainModule.FileName) });

        Assert.That(plugin.Version, Is.EqualTo("1.0"));
    }

    // A miss logs the hash and the size of the main module once, so the author can copy them into the option.
    [Test]
    public void Version_NoMatch_ReturnsEmptyAndLogsHashAndSize()
    {
        var main = _game!.MainModule;
        var plugin = Initialize(new { version = "1.0", memorySize = 1 });

        string first = plugin.Version;
        string second = plugin.Version;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first, Is.Empty);
            Assert.That(second, Is.Empty);
            Assert.That(_trace!.Texts, Is.EqualTo(
            [
                "[info] [asl-help] version: none",
                "[info] [asl-help] hash: " + HashOf(main.FileName),
                "[info] [asl-help] memory size: " + main.ModuleMemorySize,
            ]));
        }
    }

    // The detected version belongs to 1 process, so a new process detects and logs it again.
    [Test]
    public void Version_AfterTheProcessChanged_DetectsAgain()
    {
        var plugin = Initialize(new { version = "1.0", memorySize = _game!.MainModule.ModuleMemorySize });
        _ = plugin.Version;

        using var next = Process.GetCurrentProcess();
        _host.Game = next;
        plugin.Update();
        _ = plugin.Version;

        Assert.That(_trace!.Texts.Count(static line => line == "[info] [asl-help] version: 1.0"), Is.EqualTo(2));
    }

    // The miss belongs to 1 process too, so a new process that still doesn't match logs the hash and the size again.
    [Test]
    public void Version_NoMatchAfterTheProcessChanged_LogsTheMissAgain()
    {
        var plugin = Initialize(new { version = "1.0", memorySize = 1 });
        _ = plugin.Version;

        using var next = Process.GetCurrentProcess();
        _host.Game = next;
        plugin.Update();
        _ = plugin.Version;

        Assert.That(_trace!.Texts.Count(static line => line == "[info] [asl-help] version: none"), Is.EqualTo(2));
    }

    // A version with a module checks the hash of that file, so the same hash on the main module doesn't match.
    [Test]
    public void Version_AHashOfAModule_MatchesOnlyThatModule()
    {
        string hash = HashOf(KernelPath());
        var plugin = Initialize(
            new { version = "main", hash },
            new { version = "kernel", hash, module = "KERNEL32.DLL" });

        Assert.That(plugin.Version, Is.EqualTo("kernel"));
    }

    // A version only matches when the hash and the size match, so the right size with a wrong hash doesn't.
    [Test]
    public void Version_SizeMatchesButHashDoesNot_ReturnsEmpty()
    {
        var plugin = Initialize(new { version = "1.0", hash = new string('0', 64), memorySize = _game!.MainModule.ModuleMemorySize });

        Assert.That(plugin.Version, Is.Empty);
    }

    // The message of GetHash and GetMemorySize has the module that isn't loaded.
    [Test]
    public void GetHashAndGetMemorySize_AModuleThatIsNotLoaded_ThrowWithTheName()
    {
        var plugin = Initialize([]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                () => plugin.GetHash("missing.dll"),
                Throws.InvalidOperationException.With.Message.EqualTo("Module missing.dll isn't loaded."));
            Assert.That(
                () => plugin.GetMemorySize("missing.dll"),
                Throws.InvalidOperationException.With.Message.EqualTo("Module missing.dll isn't loaded."));
        }
    }

    // Version throws when the versions option is empty and the message has the option name.
    [Test]
    public void Version_WithoutVersions_ThrowsWithTheOption()
    {
        _plugin = new(_host);
        _plugin.Initialize();

        Assert.That(() => _plugin.Version, Throws.InvalidOperationException.With.Message.Contains("versions option"));
    }

    // The hash is of the file on disk, as 64 lowercase hex digits.
    [Test]
    public void GetHash_OfTheMainModule_IsTheLowerHexSha256OfTheFile()
    {
        var plugin = Initialize([]);

        string hash = plugin.GetHash();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(hash, Is.EqualTo(HashOf(_game!.MainModule.FileName)));
            Assert.That(hash, Does.Match("^[0-9a-f]{64}$"));
        }
    }

    // A module name hashes the file of that module, not the executable.
    [Test]
    public void GetHash_OfAModule_HashesThatFile()
    {
        var plugin = Initialize([]);

        Assert.That(plugin.GetHash("kernel32.dll"), Is.EqualTo(HashOf(KernelPath())));
    }

    // The size is the image size in memory, the same number as ModuleMemorySize.
    [Test]
    public void GetMemorySize_OfTheMainModule_IsModuleMemorySize()
    {
        var plugin = Initialize([]);

        Assert.That(plugin.GetMemorySize(), Is.EqualTo(_game!.MainModule.ModuleMemorySize));
    }

    private static string HashOf(string path)
    {
        using var stream = File.OpenRead(path);
        using var sha256 = SHA256.Create();

        return string.Concat(sha256.ComputeHash(stream).Select(static part => part.ToString("x2", null)));
    }

    private string KernelPath()
    {
        return _game!.Modules.Cast<ProcessModule>()
            .Single(static module => string.Equals(module.ModuleName, "kernel32.dll", StringComparison.OrdinalIgnoreCase)).FileName;
    }

    private FakePlugin Initialize(params object[] versions)
    {
        _plugin = new(_host);
        _plugin.Initialize(new { versions });

        return _plugin;
    }
}
