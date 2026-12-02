using AslHelp.Memory;
using AslHelp.Memory.Remote;
using AslHelp.Plugins.Errors;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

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

    // The engine attaches once per process and gets an open memory and the executable of the game.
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
            Assert.That(engine.MainModule?.Name, Is.EqualTo(host.Game!.MainModule.ModuleName).IgnoreCase);
            Assert.That(engine.Memory?.Layout.PointerSize, Is.EqualTo(IntPtr.Size));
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

    // init {} runs again on every tick while it throws, so the 63 uses after a failure throw the kept message without an attach.
    [Test]
    public void Surface_AttachFails_ThrowsItsMessageAndTriesAgain64UsesLater()
    {
        FakePlugin plugin = new(new FakeScriptHost { Game = CurrentProcess() });
        FakeEngine engine = new() { Error = new FakeError("The table isn't there yet.") };
        AttachedEngine<object> attached = new(plugin, engine);
        plugin.Initialize();

        List<string> messages = [];
        for (int i = 0; i < 64; i++)
        {
            messages.Add(Assert.Throws<InvalidOperationException>(() => _ = attached.Surface)!.Message);
        }

        int attachesBefore = engine.Attaches;
        var surface = attached.Surface;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(messages, Is.All.EqualTo("The table isn't there yet."));
            Assert.That(attachesBefore, Is.EqualTo(1));
            Assert.That(surface, Is.Not.Null);
            Assert.That(engine.Attaches, Is.EqualTo(2));
        }
    }

    // A game that's still starting can be ready on the next tick, so an attach that isn't ready yet tries again on the next use.
    [Test]
    public void Surface_AttachNotReady_TriesAgainOnTheNextUse()
    {
        FakePlugin plugin = new(new FakeScriptHost { Game = CurrentProcess() });
        FakeEngine engine = new() { Error = new AttachNotReadyError(new FakeError("The game isn't ready.")) };
        AttachedEngine<object> attached = new(plugin, engine);
        plugin.Initialize();

        string message = Assert.Throws<InvalidOperationException>(() => _ = attached.Surface)!.Message;
        var surface = attached.Surface;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(message, Is.EqualTo("The game isn't ready."));
            Assert.That(surface, Is.Not.Null);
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
        var failed = Assert.Throws<InvalidOperationException>(() => _ = attached.Surface);
        for (int i = 0; i < 63; i++)
        {
            _ = Assert.Throws<InvalidOperationException>(() => _ = attached.Surface);
        }

        var second = attached.Surface;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(failed?.Message, Is.EqualTo("The table isn't there yet."));
            Assert.That(second, Is.Not.SameAs(first));
            Assert.That(engine.Attaches, Is.EqualTo(3));
            Assert.That(engine.Memory, Is.SameAs(plugin.Memory.Remote));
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

    // A game that stays not ready for 200 uses gets 200 attaches, 1 per use.
    [Test]
    public void Surface_AttachNotReadyOnEveryUse_AttachesOnEveryUse()
    {
        FakePlugin plugin = new(new FakeScriptHost { Game = CurrentProcess() });
        ScriptedEngine engine = new(static _ => NotReady());
        AttachedEngine<object> attached = new(plugin, engine);
        plugin.Initialize();

        for (int i = 0; i < 200; i++)
        {
            Assert.That(() => attached.Surface, Throws.InvalidOperationException.With.Message.EqualTo("The game isn't ready."));
        }

        Assert.That(engine.Attaches, Is.EqualTo(200));
    }

    // Any other failure keeps the 63 skips, so 200 uses attach on the uses 1, 65, 129 and 193.
    [Test]
    public void Surface_AnotherFailureOnEveryUse_AttachesEvery64Uses()
    {
        FakePlugin plugin = new(new FakeScriptHost { Game = CurrentProcess() });
        ScriptedEngine engine = new(static _ => new FakeError("The table isn't there."));
        AttachedEngine<object> attached = new(plugin, engine);
        plugin.Initialize();

        List<int> attachUses = [];
        for (int use = 1; use <= 200; use++)
        {
            int before = engine.Attaches;
            Assert.That(() => attached.Surface, Throws.InvalidOperationException.With.Message.EqualTo("The table isn't there."));
            if (engine.Attaches != before)
            {
                attachUses.Add(use);
            }
        }

        Assert.That(attachUses, Is.EqualTo([1, 65, 129, 193]));
    }

    // Not ready and another failure take turns, so each not ready tries on the next use and each other failure waits 64 uses.
    [Test]
    public void Surface_NotReadyAndAnotherFailureTakeTurns_EachKeepsItsOwnWait()
    {
        FakePlugin plugin = new(new FakeScriptHost { Game = CurrentProcess() });
        ScriptedEngine engine = new(static attach => attach % 2 == 1 ? NotReady() : new FakeError("The table isn't there."));
        AttachedEngine<object> attached = new(plugin, engine);
        plugin.Initialize();

        List<int> attachUses = [];
        List<string> messages = [];
        for (int use = 1; use <= 140; use++)
        {
            int before = engine.Attaches;
            messages.Add(Assert.Throws<InvalidOperationException>(() => _ = attached.Surface)!.Message);
            if (engine.Attaches != before)
            {
                attachUses.Add(use);
            }
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(attachUses, Is.EqualTo([1, 2, 66, 67, 131, 132]));
            Assert.That(messages[0], Is.EqualTo("The game isn't ready."));
            Assert.That(messages.Skip(1).Take(64), Is.All.EqualTo("The table isn't there."));
            Assert.That(messages[65], Is.EqualTo("The game isn't ready."));
        }
    }

    // A game that is ready after 10 uses gets 11 attaches and then keeps its surface without another attach.
    [Test]
    public void Surface_ReadyAfterTenNotReadyUses_AttachesOnceMoreAndKeepsTheSurface()
    {
        FakePlugin plugin = new(new FakeScriptHost { Game = CurrentProcess() });
        ScriptedEngine engine = new(static attach => attach <= 10 ? NotReady() : Result.Ok(new object()));
        AttachedEngine<object> attached = new(plugin, engine);
        plugin.Initialize();

        for (int i = 0; i < 10; i++)
        {
            Assert.That(() => attached.Surface, Throws.InvalidOperationException);
        }

        var surface = attached.Surface;
        for (int i = 0; i < 100; i++)
        {
            Assert.That(attached.Surface, Is.SameAs(surface));
        }

        Assert.That(engine.Attaches, Is.EqualTo(11));
    }

    // A new process that isn't ready yet tries on every use and never returns the surface of the old process.
    [Test]
    public void Surface_NotReadyOnANewProcess_TriesOnEveryUseWithoutTheOldSurface()
    {
        FakeScriptHost host = new() { Game = CurrentProcess() };
        FakePlugin plugin = new(host);
        ScriptedEngine engine = new(static attach => attach is 1 or >= 5 ? Result.Ok(new object()) : NotReady());
        AttachedEngine<object> attached = new(plugin, engine);
        plugin.Initialize();
        var first = attached.Surface;

        host.Game = CurrentProcess();
        for (int i = 0; i < 3; i++)
        {
            Assert.That(() => attached.Surface, Throws.InvalidOperationException.With.Message.EqualTo("The game isn't ready."));
        }

        var second = attached.Surface;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(second, Is.Not.SameAs(first));
            Assert.That(engine.Attaches, Is.EqualTo(5));
        }
    }

    // LiveSplit can drop the game while the engine attaches, so the next use throws not connected and a new game attaches at once.
    [Test]
    public void Surface_TheGameExitsDuringTheAttach_ThrowsNotConnectedAndAttachesToTheNextGame()
    {
        FakeScriptHost host = new() { Game = CurrentProcess() };
        FakePlugin plugin = new(host);
        ScriptedEngine engine = new(attach =>
        {
            if (attach == 1)
            {
                host.Game = null;
                return NotReady();
            }

            return new object();
        });
        AttachedEngine<object> attached = new(plugin, engine);
        plugin.Initialize();

        string first = Assert.Throws<InvalidOperationException>(() => _ = attached.Surface)!.Message;
        string second = Assert.Throws<InvalidOperationException>(() => _ = attached.Surface)!.Message;
        host.Game = CurrentProcess();
        var surface = attached.Surface;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first, Is.EqualTo("The game isn't ready."));
            Assert.That(second, Does.Contain("init {}"));
            Assert.That(surface, Is.Not.Null);
            Assert.That(engine.Attaches, Is.EqualTo(2));
        }
    }

    // An engine that throws instead of returning an error throws through the surface and tries again on the next use.
    [Test]
    public void Surface_AnEngineThatThrows_ThrowsItsExceptionAndTriesAgain()
    {
        FakePlugin plugin = new(new FakeScriptHost { Game = CurrentProcess() });
        ScriptedEngine engine = new(static attach => attach == 1 ? throw new FormatException("bad table") : new object());
        AttachedEngine<object> attached = new(plugin, engine);
        plugin.Initialize();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => attached.Surface, Throws.TypeOf<FormatException>().With.Message.EqualTo("bad table"));
            Assert.That(attached.Surface, Is.Not.Null);
            Assert.That(engine.Attaches, Is.EqualTo(2));
        }
    }

    // An engine that throws on a new process doesn't leave the surface of the old process for the next use.
    [Test]
    public void Surface_AnEngineThatThrowsOnANewProcess_DoesntReturnTheOldSurface()
    {
        FakeScriptHost host = new() { Game = CurrentProcess() };
        FakePlugin plugin = new(host);
        ScriptedEngine engine = new(static attach => attach == 2 ? throw new FormatException("bad table") : new object());
        AttachedEngine<object> attached = new(plugin, engine);
        plugin.Initialize();
        var first = attached.Surface;

        host.Game = CurrentProcess();
        Assert.That(() => attached.Surface, Throws.TypeOf<FormatException>());
        var second = attached.Surface;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(second, Is.Not.SameAs(first));
            Assert.That(engine.Attaches, Is.EqualTo(3));
        }
    }

    // A not ready error inside another error isn't the not ready error, so it keeps the 63 skips.
    [Test]
    public void Surface_ANotReadyErrorAsTheCauseOfAnother_KeepsTheSkips()
    {
        FakePlugin plugin = new(new FakeScriptHost { Game = CurrentProcess() });
        ScriptedEngine engine = new(static _ => new WrappingError(NotReady()));
        AttachedEngine<object> attached = new(plugin, engine);
        plugin.Initialize();

        for (int i = 0; i < 64; i++)
        {
            Assert.That(() => attached.Surface, Throws.InvalidOperationException.With.Message.EqualTo("The game isn't ready."));
        }

        Assert.That(engine.Attaches, Is.EqualTo(1));
    }

    private static AttachNotReadyError NotReady()
    {
        return new AttachNotReadyError(new FakeError("The game isn't ready."));
    }

    private Process CurrentProcess()
    {
        var process = Process.GetCurrentProcess();
        _processes.Add(process);

        return process;
    }
}

file sealed class ScriptedEngine(
    Func<int, Result<object>> attach) : IEngine<object>
{
    public int Attaches { get; private set; }

    public Result<object> Attach(RemoteProcessMemory memory, MemoryModule mainModule)
    {
        Attaches++;

        return attach(Attaches);
    }
}

file sealed record WrappingError(
    ResultError Cause) : ResultError
{
    public override string Message => Cause.Message;
}
