using AslHelp.Plugins.Tests;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace AslHelp.Plugins.Unreal.Tests;

public sealed class PluginProfilesTests
{
    private const string Version = "4.19.2";

    private static readonly string[] _emptyProfile = [""];
    private static readonly string?[] _nullProfile = [null];
    private static readonly string[] _sameProfileTwice = ["game.json", "./game.json"];

    private readonly List<Process> _processes = [];

    private string _folder = "";
    private FakeScriptHost _host = new();
    private Plugin? _plugin;
    private TraceRecorder? _trace;

    private static string Platform => Environment.Is64BitProcess ? "win-x64" : "win-x86";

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

    // An empty entry resolves to the folder of the script, which doesn't open as a file, so the message shows the folder.
    [Test]
    public void Unreal_AnEmptyProfilesEntry_ThrowsWithTheScriptFolder()
    {
        _plugin!.Initialize(new { unreal = new { version = Version, profiles = _emptyProfile } });

        Assert.That(() => _plugin!.Unreal, Throws.InvalidOperationException.With.Message.StartsWith($"Can't read the profile {_folder}"));
    }

    // The options check doesn't look into the items of a list, so the attach shows the option instead of an empty path.
    [Test]
    public void Unreal_ANullProfilesEntry_ThrowsWithTheOption()
    {
        _plugin!.Initialize(new { unreal = new { version = Version, profiles = _nullProfile } });

        Assert.That(() => _plugin!.Unreal, Throws.InvalidOperationException.With.Message.EqualTo("An entry of unreal.profiles is null."));
    }

    // The same file loads twice. The 2nd copy wins its versions like any later file, so the pick is that path.
    [Test]
    public void Unreal_TheSameProfilesFileTwice_PicksIt()
    {
        string path = Path.Combine(_folder, "game.json");
        File.Copy(ProfilePath(), path);
        _plugin!.Initialize(new { unreal = new { version = Version, profiles = _sameProfileTwice } });

        Assert.That(() => _plugin!.Unreal, Throws.InvalidOperationException);

        Assert.That(_trace!.Texts, Has.One.EndsWith("unreal profile: " + path));
    }

    // development changes the key the catalog looks for, so the plugin logs the platform and the document of a development build.
    [Test]
    public void Unreal_TheDevelopmentConfiguration_PicksADevelopmentDocument()
    {
        _plugin!.Initialize(new { unreal = new { version = Version, configuration = "development" } });

        Assert.That(() => _plugin!.Unreal, Throws.InvalidOperationException);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_trace!.Texts, Has.One.EndsWith($"unreal platform: {Platform}-development"));
            Assert.That(_trace.Texts, Has.One.EndsWith($"unreal profile: Profiles/unreal4-4.18.3-{Platform}-development.json"));
        }
    }

    // A choice ignores case like the other options, so Shipping picks the same document as shipping.
    [Test]
    public void Unreal_AConfigurationInAnotherCase_PicksTheShippingDocument()
    {
        _plugin!.Initialize(new { unreal = new { version = Version, configuration = "Shipping" } });

        Assert.That(() => _plugin!.Unreal, Throws.InvalidOperationException.With.Message.StartsWith($"The {Version} profile doesn't fit the game"));

        Assert.That(_trace!.Texts, Has.One.EndsWith($"unreal profile: Profiles/unreal4-4.18.3-{Platform}-shipping.json"));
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
}
