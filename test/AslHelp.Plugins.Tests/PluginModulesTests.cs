using NUnit.Framework;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace AslHelp.Plugins.Tests;

// List the modules of the test process, which the plugin opens like a game.
public sealed class PluginModulesTests
{
    private Process? _game;
    private FakeScriptHost _host = new();
    private FakePlugin? _plugin;

    [SetUp]
    public void SetUp()
    {
        _game = Process.GetCurrentProcess();
        _host = new() { Game = _game };
        _plugin = new(_host);
        _plugin.Initialize();
    }

    [TearDown]
    public void TearDown()
    {
        _plugin?.Shutdown();
        _game?.Dispose();
    }

    // Keys and Values show the modules found so far, as a copy that a later lookup doesn't change.
    [Test]
    public void KeysAndValues_BeforeAndAfterALookup_AreCopiesOfTheFoundModules()
    {
        var modules = _plugin!.Memory.Modules;
        var keysBefore = modules.Keys;

        var kernel32 = modules["kernel32.dll"];
        var keysAfter = modules.Keys;
        var values = modules.Values;
        _ = modules.ToArray();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(keysBefore, Is.Empty);
            Assert.That(keysAfter, Does.Contain(kernel32.Name));
            Assert.That(values, Does.Contain(kernel32));
            Assert.That(keysAfter.Count(), Is.LessThan(modules.Keys.Count()));
        }
    }

    // A lookup by name inside a foreach over the modules keeps the foreach going.
    [Test]
    public void Indexer_InsideAForeachOverTheModules_KeepsTheForeachGoing()
    {
        var modules = _plugin!.Memory.Modules;
        int listed = 0;

        foreach (var module in modules)
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(modules[module.Name], Is.SameAs(module));
                Assert.That(modules.TryGetValue("missing.dll", out _), Is.False);
            }

            listed++;
        }

        Assert.That(listed, Is.EqualTo(modules.Count()));
    }

    // A foreach over Keys while lookups add modules reads its copy to the end.
    [Test]
    public void Keys_EnumeratedWhileLookupsAddModules_DoesntThrow()
    {
        var modules = _plugin!.Memory.Modules;
        _ = modules["kernel32.dll"];

        Assert.That(
            () =>
            {
                foreach (string key in modules.Keys)
                {
                    _ = modules.ToArray();
                    _ = modules[key];
                }
            },
            Throws.Nothing);
    }

    // A lookup takes the file name only, so an empty name, a path or a name with a blank around it isn't a loaded module.
    [TestCase("")]
    [TestCase(" kernel32.dll")]
    [TestCase("kernel32.dll ")]
    [TestCase("kernel32")]
    [TestCase("C:\\Windows\\System32\\kernel32.dll")]
    public void Indexer_ANameThatIsntAFileName_ThrowsNotLoaded(string name)
    {
        var modules = _plugin!.Memory.Modules;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => modules[name], Throws.InvalidOperationException.With.Message.EqualTo($"Module {name} isn't loaded."));
            Assert.That(modules.ContainsKey(name), Is.False);
        }
    }

    // A null name throws ArgumentNullException in every lookup.
    [Test]
    public void Lookups_ANullName_ThrowArgumentNull()
    {
        var modules = _plugin!.Memory.Modules;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => modules[null!], Throws.ArgumentNullException);
            Assert.That(() => modules.TryGetValue(null!, out _), Throws.ArgumentNullException);
            Assert.That(() => modules.ContainsKey(null!), Throws.ArgumentNullException);
        }
    }

    // A name in any case finds the same module. Keys keeps the name as Windows lists it.
    [Test]
    public void Indexer_TheNameInThreeCases_FindsOneModule()
    {
        var modules = _plugin!.Memory.Modules;

        var lower = modules["kernel32.dll"];
        var upper = modules["KERNEL32.DLL"];
        var mixed = modules["Kernel32.Dll"];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(upper, Is.SameAs(lower));
            Assert.That(mixed, Is.SameAs(lower));
            Assert.That(modules.Keys.Count(static key => string.Equals(key, "kernel32.dll", StringComparison.OrdinalIgnoreCase)), Is.EqualTo(1));
            Assert.That(modules.Keys, Does.Contain(lower.Name));
        }
    }

    // A module found before the game process changed belongs to the old process, so a lookup by its name throws.
    [Test]
    public void Indexer_AFoundModuleAfterTheGameProcessChanged_Throws()
    {
        var memory = _plugin!.Memory;
        _ = memory.Modules["kernel32.dll"];
        _ = memory.MainModule;
        using var next = Process.GetCurrentProcess();
        _host.Game = next;
        _plugin.Update();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => memory.Modules["kernel32.dll"], Throws.InvalidOperationException);
            Assert.That(() => memory.MainModule, Throws.InvalidOperationException);
            Assert.That(() => memory.Read<int>("kernel32.dll", 0L), Throws.InvalidOperationException);
            Assert.That(memory.Modules.TryGetValue("kernel32.dll", out _), Is.False);
        }
    }

    // The main module is the 1st module of the list and its file is the executable of the process.
    [Test]
    public void MainModule_AfterAForeach_IsTheFirstListedModule()
    {
        var modules = _plugin!.Memory.Modules;
        var first = modules.First();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_plugin.Memory.MainModule, Is.SameAs(first));
            Assert.That(Path.GetFileName(first.Path), Is.EqualTo(first.Name).IgnoreCase);
        }
    }
}
