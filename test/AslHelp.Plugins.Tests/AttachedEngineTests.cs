using NUnit.Framework;
using System.Collections.Generic;
using System.Diagnostics;

namespace AslHelp.Plugins.Tests;

public sealed class AttachedEngineTests
{
    private readonly List<Process> _processes = [];

    [TearDown]
    public void TearDown()
    {
        foreach (var process in _processes)
        {
            process.Dispose();
        }

        _processes.Clear();
    }

    // The engine attaches once per process and gets the game of the script and an open memory.
    [Test]
    public void Surface_FirstUse_AttachesOnce()
    {
        FakeScriptHost host = new() { Game = CurrentProcess() };
        FakePlugin plugin = new(host);
        FakeEngine engine = new();
        AttachedEngine<object> attached = new(plugin, engine);
        plugin.Initialize();

        var first = attached.Surface;
        var second = attached.Surface;
        var third = attached.Surface;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(engine.Attaches, Is.EqualTo(1));
            Assert.That(second, Is.SameAs(first));
            Assert.That(third, Is.SameAs(first));
            Assert.That(engine.Game, Is.SameAs(host.Game));
            Assert.That(engine.Memory?.Layout.PointerSize, Is.EqualTo(System.IntPtr.Size));
        }
    }

    // Without a game the engine doesn't attach and the message points to init {}.
    [Test]
    public void Surface_WithoutAGame_ThrowsNotConnected()
    {
        FakePlugin plugin = new(new FakeScriptHost());
        FakeEngine engine = new();
        AttachedEngine<object> attached = new(plugin, engine);
        plugin.Initialize();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => attached.Surface, Throws.InvalidOperationException.With.Message.Contains("init {}"));
            Assert.That(engine.Attaches, Is.Zero);
        }
    }

    // init {} runs again while it throws, so the next use tries the attach again.
    [Test]
    public void Surface_AttachFails_ThrowsItsMessageAndTriesAgain()
    {
        FakePlugin plugin = new(new FakeScriptHost { Game = CurrentProcess() });
        FakeEngine engine = new() { Error = new FakeError("The table isn't there yet.") };
        AttachedEngine<object> attached = new(plugin, engine);
        plugin.Initialize();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => attached.Surface, Throws.InvalidOperationException.With.Message.EqualTo("The table isn't there yet."));
            Assert.That(attached.Surface, Is.Not.Null);
            Assert.That(engine.Attaches, Is.EqualTo(2));
        }
    }

    // A new Process object is a new game, so the engine attaches again and returns a new surface.
    [Test]
    public void Surface_AfterTheProcessChanges_AttachesAgain()
    {
        FakeScriptHost host = new() { Game = CurrentProcess() };
        FakePlugin plugin = new(host);
        FakeEngine engine = new();
        AttachedEngine<object> attached = new(plugin, engine);
        plugin.Initialize();
        var first = attached.Surface;

        host.Game = CurrentProcess();
        var second = attached.Surface;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(second, Is.Not.SameAs(first));
            Assert.That(engine.Attaches, Is.EqualTo(2));
        }
    }

    // LiveSplit clears its game before exit {} runs. The old surface would read through the closed memory.
    [Test]
    public void Surface_AfterExit_ThrowsNotConnected()
    {
        FakeScriptHost host = new() { Game = CurrentProcess() };
        FakePlugin plugin = new(host);
        AttachedEngine<object> attached = new(plugin, new FakeEngine());
        plugin.Initialize();
        _ = attached.Surface;

        host.Game = null;
        plugin.Exit();

        Assert.That(() => attached.Surface, Throws.InvalidOperationException.With.Message.Contains("init {}"));
    }

    // Exit with the game still set opens a new memory on the next use, so the engine attaches to it again.
    [Test]
    public void Surface_AfterExitWithTheSameGame_AttachesAgain()
    {
        FakePlugin plugin = new(new FakeScriptHost { Game = CurrentProcess() });
        FakeEngine engine = new();
        AttachedEngine<object> attached = new(plugin, engine);
        plugin.Initialize();
        var first = attached.Surface;
        var firstMemory = engine.Memory;

        plugin.Exit();
        var second = attached.Surface;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(second, Is.Not.SameAs(first));
            Assert.That(engine.Memory, Is.Not.SameAs(firstMemory));
        }
    }

    // A failed attach on a new process doesn't fall back to the surface of the old process.
    [Test]
    public void Surface_AttachFailsOnANewProcess_ThrowsAndThenAttachesToIt()
    {
        FakeScriptHost host = new() { Game = CurrentProcess() };
        FakePlugin plugin = new(host);
        FakeEngine engine = new();
        AttachedEngine<object> attached = new(plugin, engine);
        plugin.Initialize();
        var first = attached.Surface;

        host.Game = CurrentProcess();
        engine.Error = new FakeError("The table isn't there yet.");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => attached.Surface, Throws.InvalidOperationException.With.Message.EqualTo("The table isn't there yet."));
            Assert.That(attached.Surface, Is.Not.SameAs(first));
            Assert.That(engine.Attaches, Is.EqualTo(3));
            Assert.That(engine.Game, Is.SameAs(host.Game));
        }
    }

    // The surface needs Initialize like every member a script calls after startup {}.
    [Test]
    public void Surface_BeforeInitialize_ThrowsWithInitialize()
    {
        FakeEngine engine = new();
        AttachedEngine<object> attached = new(new FakePlugin(new FakeScriptHost { Game = CurrentProcess() }), engine);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => attached.Surface, Throws.InvalidOperationException.With.Message.Contains("Initialize"));
            Assert.That(engine.Attaches, Is.Zero);
        }
    }

    private Process CurrentProcess()
    {
        var process = Process.GetCurrentProcess();
        _processes.Add(process);

        return process;
    }
}
