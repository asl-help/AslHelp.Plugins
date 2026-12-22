using AslHelp.Memory;
using AslHelp.Memory.Remote;
using AslHelp.Plugins.Members;
using AslHelp.Plugins.Tests.Sample;
using AslHelp.Plugins.Watching;
using LiveSplit.ComponentUtil;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace AslHelp.Plugins.Tests;

public sealed class PluginBaseTests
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

    // Initialize returns the plugin, so a script can chain it after CreateInstance.
    [Test]
    public void Initialize_InStartup_ReturnsThePlugin()
    {
        FakePlugin plugin = new(new FakeScriptHost());

        Assert.That(plugin.Initialize(), Is.SameAs(plugin));
    }

    // A 2nd Initialize in startup {} throws, because the script already initialized the plugin.
    [Test]
    public void Initialize_ASecondTime_ThrowsWithStartup()
    {
        FakePlugin plugin = new(new FakeScriptHost());
        plugin.Initialize();

        Assert.That(() => plugin.Initialize(), Throws.InvalidOperationException.With.Message.Contains("startup {}"));
    }

    // The message has the action of the wrong call, so the script author finds the line.
    [Test]
    public void Initialize_InInit_ThrowsWithTheAction()
    {
        FakePlugin plugin = new(new FakeScriptHost { CurrentAction = "init" });

        Assert.That(
            () => plugin.Initialize(),
            Throws.InvalidOperationException.With.Message.Contains("init").And.Message.Contains("startup"));
    }

    // Every member a script calls after startup {} needs Initialize first.
    [TestCase("Update")]
    [TestCase("Exit")]
    [TestCase("Watchers")]
    [TestCase("Game get")]
    [TestCase("Game set")]
    [TestCase("Memory")]
    [TestCase("Version")]
    [TestCase("GetHash")]
    [TestCase("GetMemorySize")]
    [TestCase("Watch")]
    [TestCase("WatchFile")]
    public void Member_BeforeInitialize_ThrowsWithInitialize(string member)
    {
        FakePlugin plugin = new(new FakeScriptHost());

        Assert.That(() => Call(plugin, member), Throws.InvalidOperationException.With.Message.Contains("Initialize"));
    }

    // Shutdown closes the memory, so the memory members throw with shutdown {} instead of reading a closed handle.
    [TestCase("Memory")]
    [TestCase("Version")]
    [TestCase("GetHash")]
    [TestCase("GetMemorySize")]
    [TestCase("Watch")]
    [TestCase("WatchFile")]
    public void Member_AfterShutdown_ThrowsWithShutdown(string member)
    {
        FakePlugin plugin = new(new FakeScriptHost { Game = CurrentProcess() });
        plugin.Initialize();
        _ = plugin.Memory;

        plugin.Shutdown();

        Assert.That(() => Call(plugin, member), Throws.InvalidOperationException.With.Message.Contains("shutdown {}"));
    }

    // LiveSplit gives the script a new Process object when it connects to a new process, even without exit {}.
    [Test]
    public void Update_ADifferentProcessObject_ClearsTheWatchers()
    {
        FakeScriptHost host = new() { Game = CurrentProcess() };
        FakePlugin plugin = new(host);
        FakeEngine engine = new();
        AttachedEngine<object> attached = new(plugin, engine);
        plugin.Initialize();
        plugin.Watchers["hp"] = new FakeWatcherSource<int>(1);
        _ = attached.Surface;

        host.Game = CurrentProcess();
        plugin.Update();
        _ = attached.Surface;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => plugin.Watchers["hp"], Throws.TypeOf<KeyNotFoundException>());
            Assert.That(engine.Attaches, Is.EqualTo(2));
            Assert.That(engine.Memory, Is.SameAs(plugin.Memory.Remote));
        }
    }

    // The plugin compares the process by reference, so the same object doesn't open the memory again each tick.
    [Test]
    public void Update_TheSameProcess_KeepsTheWatchers()
    {
        FakeScriptHost host = new() { Game = CurrentProcess() };
        FakePlugin plugin = new(host);
        FakeEngine engine = new();
        AttachedEngine<object> attached = new(plugin, engine);
        plugin.Initialize();
        plugin.Watchers["hp"] = new FakeWatcherSource<int>(1);
        object watcher = plugin.Watchers["hp"];
        _ = attached.Surface;

        plugin.Update();
        plugin.Update();
        _ = attached.Surface;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plugin.Watchers["hp"], Is.SameAs(watcher));
            Assert.That(engine.Attaches, Is.EqualTo(1));
        }
    }

    // LiveSplit reads its own field after init {} returns, so the null only reaches it on the next Update.
    [Test]
    public void Game_SetToNull_ReadsNullAtOnceAndReachesTheHostOnUpdate()
    {
        var game = CurrentProcess();
        FakeScriptHost host = new() { Game = game };
        FakePlugin plugin = new(host);
        plugin.Initialize();

        plugin.Game = null;
        var before = plugin.Game;
        var hostBefore = host.Game;
        plugin.Update();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(before, Is.Null);
            Assert.That(hostBefore, Is.SameAs(game));
            Assert.That(host.Game, Is.Null);
        }
    }

    // A process set after a null replaces the pending null, so the next Update doesn't clear it.
    [Test]
    public void Game_SetToAProcess_WritesTheHost()
    {
        FakeScriptHost host = new() { Game = CurrentProcess() };
        FakePlugin plugin = new(host);
        plugin.Initialize();
        var game = CurrentProcess();

        plugin.Game = null;
        plugin.Game = game;
        plugin.Update();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(host.Game, Is.SameAs(game));
            Assert.That(plugin.Game, Is.SameAs(game));
        }
    }

    // LiveSplit connects to the game after exit {} of the launcher, so the null of the launcher doesn't hide the game.
    [Test]
    public void Game_SetToNullThenAnotherProcessWithoutUpdate_ReadsTheOtherProcess()
    {
        FakeScriptHost host = new() { Game = CurrentProcess() };
        FakePlugin plugin = new(host);
        FakeEngine engine = new();
        AttachedEngine<object> attached = new(plugin, engine);
        plugin.Initialize();
        var game = CurrentProcess();

        plugin.Game = null;
        plugin.Exit();
        host.Game = game;
        _ = attached.Surface;
        plugin.Update();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plugin.Game, Is.SameAs(game));
            Assert.That(engine.Memory, Is.SameAs(plugin.Memory.Remote));
            Assert.That(host.Game, Is.SameAs(game));
        }
    }

    // init {} registers the watchers again for the next process, so exit {} removes them.
    [Test]
    public void Exit_WithWatchers_ClearsThem()
    {
        FakePlugin plugin = new(new FakeScriptHost { Game = CurrentProcess() });
        plugin.Initialize();
        plugin.Watchers["hp"] = new FakeWatcherSource<int>(1);

        plugin.Exit();

        Assert.That(() => plugin.Watchers["hp"], Throws.TypeOf<KeyNotFoundException>().With.Message.Contains("hp"));
    }

    // Every member that reads the game throws after Shutdown, but a 2nd Shutdown and Exit don't.
    [Test]
    public void Shutdown_ThenAMemberThatReadsTheGame_ThrowsWithShutdown()
    {
        FakePlugin plugin = new(new FakeScriptHost { Game = CurrentProcess() });
        plugin.Initialize();

        plugin.Shutdown();
        plugin.Shutdown();
        plugin.Exit();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => plugin.Watchers, Throws.InvalidOperationException.With.Message.Contains("shutdown {}"));
            Assert.That(() => plugin.Game, Throws.InvalidOperationException.With.Message.Contains("shutdown {}"));
            Assert.That(plugin.Update, Throws.InvalidOperationException.With.Message.Contains("shutdown {}"));
        }
    }

    // Process 0 is the idle process, which OpenProcess always refuses.
    [Test]
    public void Update_ProcessThatCantBeOpened_SurfaceThrowsWithTheProcess()
    {
        var idle = Process.GetProcessById(0);
        _processes.Add(idle);
        FakeScriptHost host = new() { Game = idle };
        FakePlugin plugin = new(host);
        FakeEngine engine = new();
        AttachedEngine<object> attached = new(plugin, engine);
        plugin.Initialize();

        plugin.Update();
        var refused = Assert.Throws<InvalidOperationException>(() => _ = attached.Surface);
        host.Game = CurrentProcess();
        plugin.Update();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(refused?.Message, Does.Contain("process 0: "));
            Assert.That(attached.Surface, Is.Not.Null);
            Assert.That(engine.Attaches, Is.EqualTo(1));
        }
    }

    // Process 4 is the System process, which OpenProcess refuses with access denied, so the message adds the admin hint.
    [Test]
    public void Update_AProcessThatDeniesAccess_SurfaceThrowsWithAdmin()
    {
        var system = Process.GetProcessById(4);
        _processes.Add(system);
        FakePlugin plugin = new(new FakeScriptHost { Game = system });
        AttachedEngine<object> attached = new(plugin, new FakeEngine());
        plugin.Initialize();

        Assert.That(
            () => attached.Surface,
            Throws.InvalidOperationException.With.Message.EqualTo(
                "Couldn't open process 4: Access is denied. A game that runs as admin needs LiveSplit to run as admin too."));
    }

    // A Process from GetProcessById loads its name on 1st use, which fails once the process is gone. The admin hint only fits
    // access denied, so this message doesn't have it.
    [Test]
    public void Update_AProcessThatExitedBeforeTheOpen_SurfaceThrowsWithTheId()
    {
        Process game;
        using (var started = Process.Start(new ProcessStartInfo("cmd.exe")
        {
            CreateNoWindow = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
        })!)
        {
            game = Process.GetProcessById(started.Id);
            _processes.Add(game);
            started.StandardInput.Close();
            started.WaitForExit();
        }

        // Windows keeps an exited process openable while another process still has a handle to it, also once the process list
        // dropped it.
        Assert.That(SpinWait.SpinUntil(() => !CanOpen(game), TimeSpan.FromSeconds(30)), Is.True);

        FakeScriptHost host = new() { Game = game };
        FakePlugin plugin = new(host);
        AttachedEngine<object> attached = new(plugin, new FakeEngine());
        plugin.Initialize();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plugin.Update, Throws.Nothing);
            Assert.That(
                () => attached.Surface,
                Throws.InvalidOperationException.With.Message.Contains($"process {game.Id}: ")
                    .And.Message.Not.Contains("admin"));
        }
    }

    // A failed Initialize doesn't count, so startup {} can still call it.
    [Test]
    public void Initialize_InInit_LeavesThePluginUninitialized()
    {
        FakeScriptHost host = new() { CurrentAction = "init" };
        FakePlugin plugin = new(host);

        Assert.That(() => plugin.Initialize(), Throws.InvalidOperationException);
        var beforeStartup = Assert.Throws<InvalidOperationException>(plugin.Update);
        host.CurrentAction = "startup";

        using (Assert.EnterMultipleScope())
        {
            Assert.That(beforeStartup?.Message, Does.Contain("Initialize"));
            Assert.That(plugin.Initialize(), Is.SameAs(plugin));
        }
    }

    // Exit closes the memory the engine got, so a surface kept by a script can't read the old process.
    [Test]
    public void Exit_WithAnOpenMemory_ClosesIt()
    {
        FakePlugin plugin = new(new FakeScriptHost { Game = CurrentProcess() });
        FakeEngine engine = new();
        AttachedEngine<object> attached = new(plugin, engine);
        plugin.Initialize();
        _ = attached.Surface;

        plugin.Exit();

        Assert.That(engine.Memory!.Read(Address.Zero, new byte[1]).UnwrapErr().Message, Is.EqualTo("The handle to the process is closed."));
    }

    // A new Process object closes the memory of the old one, so the handles don't pile up.
    [Test]
    public void Update_ADifferentProcessObject_ClosesTheOldMemory()
    {
        FakeScriptHost host = new() { Game = CurrentProcess() };
        FakePlugin plugin = new(host);
        FakeEngine engine = new();
        AttachedEngine<object> attached = new(plugin, engine);
        plugin.Initialize();
        _ = attached.Surface;
        var oldMemory = engine.Memory!;

        host.Game = CurrentProcess();
        plugin.Update();

        Assert.That(oldMemory.Read(Address.Zero, new byte[1]).UnwrapErr().Message, Is.EqualTo("The handle to the process is closed."));
    }

    // Shutdown closes the memory and the surface throws after it, like every other member.
    [Test]
    public void Shutdown_WithAnOpenMemory_ClosesItAndSurfaceThrows()
    {
        FakePlugin plugin = new(new FakeScriptHost { Game = CurrentProcess() });
        FakeEngine engine = new();
        AttachedEngine<object> attached = new(plugin, engine);
        plugin.Initialize();
        _ = attached.Surface;

        plugin.Shutdown();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(engine.Memory!.Read(Address.Zero, new byte[1]).UnwrapErr().Message, Is.EqualTo("The handle to the process is closed."));
            Assert.That(() => attached.Surface, Throws.InvalidOperationException.With.Message.Contains("shutdown {}"));
        }
    }

    // The plugin reads a null game at once, so the surface and the watchers drop the process before Update.
    [Test]
    public void Game_SetToNull_DropsTheProcessBeforeUpdate()
    {
        FakeScriptHost host = new() { Game = CurrentProcess() };
        FakePlugin plugin = new(host);
        FakeEngine engine = new();
        AttachedEngine<object> attached = new(plugin, engine);
        plugin.Initialize();
        plugin.Watchers["hp"] = new FakeWatcherSource<int>(1);
        _ = attached.Surface;

        plugin.Game = null;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => attached.Surface, Throws.InvalidOperationException.With.Message.Contains("init {}"));
            Assert.That(() => plugin.Watchers["hp"], Throws.TypeOf<KeyNotFoundException>());
            Assert.That(engine.Memory!.Read(Address.Zero, new byte[1]).UnwrapErr().Message, Is.EqualTo("The handle to the process is closed."));
            Assert.That(host.Game, Is.Not.Null);
        }
    }

    // A box or a closure per tick adds at least 12 bytes per iteration, so a run stays under 1 byte per iteration only
    // when nothing allocates. Take the smallest of 3 runs and don't check for 0, because the monitor counts the other
    // threads of the test host too. Set up a log file and a setting first, so the test also covers those parts.
    [Test]
    public void Update_InTheSteadyState_AllocatesNothing()
    {
        const int Iterations = 1_000_000;

        string folder = Path.Combine(Path.GetTempPath(), "AslHelp.Plugins.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        FakePlugin plugin = new(new FakeScriptHost { Game = CurrentProcess(), ScriptPath = Path.Combine(folder, "Game.asl") });
        AttachedEngine<object> attached = new(plugin, new FakeEngine());
        plugin.Initialize(new { logFiles = new[] { new { path = "run.log" } } });
        plugin.Settings.Add(new Dictionary<string, string> { ["boss"] = "Boss" });
        plugin.Watchers["hp"] = new FakeWatcherSource<int>(1000);
        var watcher = (MemoryWatcher)plugin.Watchers["hp"];
        Dictionary<string, object?> current = [];
        var watchers = plugin.Watchers;

        AppDomain.MonitoringIsEnabled = true;
        RunTicks(plugin, attached, watchers, watcher, current, 10);
        long allocated = long.MaxValue;
        for (int run = 0; run < 3; run++)
        {
            long before = AllocatedBytes();
            RunTicks(plugin, attached, watchers, watcher, current, Iterations);
            allocated = Math.Min(allocated, AllocatedBytes() - before);
        }

        plugin.Shutdown();
        Directory.Delete(folder, recursive: true);

        Assert.That(allocated, Is.LessThan(Iterations));
    }

    // 8 real value watchers put the read path of AslHelp.Memory into the measured ticks.
    [Test]
    public void Update_WithPointerWatchersInTheSteadyState_AllocatesNothing()
    {
        const int Iterations = 1_000_000;

        using NativeBlocks blocks = new();
        FakePlugin plugin = new(new FakeScriptHost { Game = CurrentProcess() });
        plugin.Initialize();
        for (int i = 0; i < 8; i++)
        {
            var block = blocks.AllocateZeroed(16);
            Marshal.WriteInt32(block, 8, i);
            plugin.Watchers["value" + i] = plugin.Watch<int>(block + 8);
        }

        Dictionary<string, object?> current = [];
        var watchers = plugin.Watchers;

        AppDomain.MonitoringIsEnabled = true;
        RunTicks(plugin, watchers, current, 10);
        long allocated = long.MaxValue;
        for (int run = 0; run < 3; run++)
        {
            long before = AllocatedBytes();
            RunTicks(plugin, watchers, current, Iterations);
            allocated = Math.Min(allocated, AllocatedBytes() - before);
        }

        plugin.Shutdown();

        Assert.That(allocated, Is.LessThan(Iterations));
    }

    // An array watcher of an address or a path keeps its array object while the values don't change, so a tick doesn't allocate.
    [Test]
    public void Update_WithArrayWatchersInTheSteadyState_AllocatesNothing()
    {
        const int Iterations = 1_000_000;

        using NativeBlocks blocks = new();
        FakePlugin plugin = new(new FakeScriptHost { Game = CurrentProcess() });
        plugin.Initialize();
        var block = blocks.AllocateZeroed(16);
        plugin.Watchers["address"] = plugin.WatchArray<int>(4, block);
        plugin.Watchers["path"] = plugin.WatchArray<int>(4, blocks.AllocatePointer(block), 0);
        Dictionary<string, object?> current = [];
        var watchers = plugin.Watchers;

        AppDomain.MonitoringIsEnabled = true;
        RunTicks(plugin, watchers, current, 10);
        long allocated = long.MaxValue;
        for (int run = 0; run < 3; run++)
        {
            long before = AllocatedBytes();
            RunTicks(plugin, watchers, current, Iterations);
            allocated = Math.Min(allocated, AllocatedBytes() - before);
        }

        plugin.Shutdown();

        Assert.That(allocated, Is.LessThan(Iterations));
    }

    // A chain of an int and a chain of a struct keep their values while the game doesn't change them, so MapTo doesn't box or wrap again.
    [Test]
    public void Update_WithAChainInTheSteadyState_AllocatesNothing()
    {
        const int Iterations = 1_000_000;

        FakePlugin plugin = new(new FakeScriptHost { Game = CurrentProcess() });
        plugin.Initialize();
        dynamic root = new MemberChain(SampleObject.CreateWorld().Path);
        plugin.Watchers["health"] = root.Player.Health;
        plugin.Watchers["pos"] = root.Player.Position;
        Dictionary<string, object?> current = [];
        var watchers = plugin.Watchers;

        AppDomain.MonitoringIsEnabled = true;
        RunTicks(plugin, watchers, current, 10);
        long allocated = long.MaxValue;
        for (int run = 0; run < 3; run++)
        {
            long before = AllocatedBytes();
            RunTicks(plugin, watchers, current, Iterations);
            allocated = Math.Min(allocated, AllocatedBytes() - before);
        }

        plugin.Shutdown();

        Assert.That(allocated, Is.LessThan(Iterations));
    }

    // A watcher without a name only builds its text for a log line, so a list of the script doesn't allocate in the steady state.
    [Test]
    public void UpdateAll_WithUnnamedWatchersInTheSteadyState_AllocatesNothing()
    {
        const int Iterations = 1_000_000;

        using NativeBlocks blocks = new();
        var game = CurrentProcess();
        FakePlugin plugin = new(new FakeScriptHost { Game = game });
        plugin.Initialize();
        MemoryWatcherList watchers = [];
        for (int i = 0; i < 8; i++)
        {
            watchers.Add(plugin.Watch<int>(blocks.Allocate(BitConverter.GetBytes(i))));
        }

        AppDomain.MonitoringIsEnabled = true;
        RunTicks(watchers, game, 10);
        long allocated = long.MaxValue;
        for (int run = 0; run < 3; run++)
        {
            long before = AllocatedBytes();
            RunTicks(watchers, game, Iterations);
            allocated = Math.Min(allocated, AllocatedBytes() - before);
        }

        plugin.Shutdown();

        Assert.That(allocated, Is.LessThan(Iterations));
    }

    // The memory belongs to 1 process, so a new Process object gets a new memory and the same object keeps it.
    [Test]
    public void Memory_ADifferentProcessObject_ReturnsANewMemory()
    {
        FakeScriptHost host = new() { Game = CurrentProcess() };
        FakePlugin plugin = new(host);
        plugin.Initialize();

        var first = plugin.Memory;
        var again = plugin.Memory;
        host.Game = CurrentProcess();
        var next = plugin.Memory;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(again, Is.SameAs(first));
            Assert.That(next, Is.Not.SameAs(first));
        }
    }

    // A path in another case is the same file on Windows and a relative path starts in the folder of the script.
    [Test]
    public void WatchFile_TheSamePathInAnotherCase_ReturnsTheSameWatcher()
    {
        string folder = Path.Combine(Path.GetTempPath(), "AslHelp.Plugins.Tests", Guid.NewGuid().ToString("N"));
        FakePlugin plugin = new(new FakeScriptHost { ScriptPath = Path.Combine(folder, "Game.asl") });
        plugin.Initialize();

        var watcher = plugin.WatchFile("game.log");
        var again = plugin.WatchFile(Path.Combine(folder, "GAME.LOG"));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(again, Is.SameAs(watcher));
            Assert.That(watcher.Path, Is.EqualTo(Path.Combine(folder, "game.log")));
        }
    }

    // A folder with spaces and chars outside ASCII still works. A path with .. ends at the same file and watcher.
    [Test]
    public void WatchFile_AnOddPathToTheSameFile_ReturnsTheSameWatcherThatReads()
    {
        string folder = Path.Combine(Path.GetTempPath(), "AslHelp.Plugins.Tests", Guid.NewGuid().ToString("N"), "spiel ordner é 日本");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "game.log");
        File.WriteAllText(path, "");
        FakePlugin plugin = new(new FakeScriptHost { ScriptPath = Path.Combine(folder, "Game.asl") });
        plugin.Initialize();

        try
        {
            var watcher = plugin.WatchFile("game.log");
            var again = plugin.WatchFile(Path.Combine("logs", "..", ".", "game.log"));
            File.AppendAllText(path, "level é 日本\n");
            plugin.Update();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(again, Is.SameAs(watcher));
                Assert.That(watcher.Lines, Is.EqualTo(["level é 日本"]));
            }
        }
        finally
        {
            plugin.Shutdown();
            Directory.Delete(Path.GetDirectoryName(folder)!, recursive: true);
        }
    }

    // .NET Framework refuses a | anywhere and a : outside the drive with the exceptions in the docs of WatchFile.
    [Test]
    public void WatchFile_AnInvalidPath_ThrowsTheDocumentedExceptions()
    {
        FakePlugin plugin = new(new FakeScriptHost());
        plugin.Initialize();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => plugin.WatchFile("game|1.log"), Throws.ArgumentException);
            Assert.That(() => plugin.WatchFile("game:1.log"), Throws.TypeOf<NotSupportedException>());
        }
    }

    // A game that appends to the log of its last run doesn't get the old lines read again after the process changed.
    [Test]
    public void WatchFile_AfterTheGameProcessChanged_KeepsThePosition()
    {
        string folder = Path.Combine(Path.GetTempPath(), "AslHelp.Plugins.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, "game.log");
        File.WriteAllText(path, "old\n");
        FakeScriptHost host = new() { Game = CurrentProcess(), ScriptPath = Path.Combine(folder, "Game.asl") };
        FakePlugin plugin = new(host);
        plugin.Initialize();

        try
        {
            _ = plugin.Memory;
            var watcher = plugin.WatchFile("game.log");
            File.AppendAllText(path, "new\n");
            host.Game = CurrentProcess();
            plugin.Update();

            Assert.That(watcher.Lines, Is.EqualTo(["new"]));
        }
        finally
        {
            plugin.Shutdown();
            Directory.Delete(folder, recursive: true);
        }
    }

    // A watcher of startup {} starts at the end of the file and keeps that position on the 1st connect to a game.
    [Test]
    public void WatchFile_TheFirstConnect_KeepsThePosition()
    {
        string folder = Path.Combine(Path.GetTempPath(), "AslHelp.Plugins.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "game.log"), "old\n");
        FakeScriptHost host = new() { ScriptPath = Path.Combine(folder, "Game.asl") };
        FakePlugin plugin = new(host);
        plugin.Initialize();

        try
        {
            var watcher = plugin.WatchFile("game.log");
            host.Game = CurrentProcess();
            plugin.Update();

            Assert.That(watcher.Lines, Is.Empty);
        }
        finally
        {
            plugin.Shutdown();
            Directory.Delete(folder, recursive: true);
        }
    }

    // A script can keep Memory in vars, so a read after a process change throws the text of the plugin.
    [Test]
    public void Memory_KeptAfterTheGameProcessChanged_ThrowsMemoryClosed()
    {
        FakeScriptHost host = new() { Game = CurrentProcess() };
        FakePlugin plugin = new(host);
        plugin.Initialize();

        var memory = plugin.Memory;
        host.Game = CurrentProcess();
        plugin.Update();

        Assert.That(() => memory.Read<int>(new IntPtr(0x10)), Throws.InvalidOperationException.With.Message.EqualTo(SR.MemoryClosed));
    }

    private static void RunTicks(FakePlugin plugin, WatcherRegistry watchers, Dictionary<string, object?> current, int count)
    {
        for (int i = 0; i < count; i++)
        {
            plugin.Update();
            watchers.MapTo(current);
        }
    }

    private static void RunTicks(MemoryWatcherList watchers, Process game, int count)
    {
        for (int i = 0; i < count; i++)
        {
            watchers.UpdateAll(game);
        }
    }

    private static bool CanOpen(Process process)
    {
        if (!RemoteProcessMemory.Open(process).TryUnwrap(out var memory))
        {
            return false;
        }

        memory.Dispose();
        return true;
    }

    private static void RunTicks(
        FakePlugin plugin,
        AttachedEngine<object> attached,
        WatcherRegistry watchers,
        MemoryWatcher watcher,
        Dictionary<string, object?> current,
        int count)
    {
        for (int i = 0; i < count; i++)
        {
            plugin.Update();
            watchers.MapTo(current);
            _ = watcher.Current;
            _ = attached.Surface;
        }
    }

    // Collect first, because the monitor only adds the allocations of a thread to the total at a collection.
    private static long AllocatedBytes()
    {
        GC.Collect();

        return AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
    }

    private static void Call(FakePlugin plugin, string member)
    {
        switch (member)
        {
            case "Update":
            {
                plugin.Update();
                break;
            }
            case "Exit":
            {
                plugin.Exit();
                break;
            }
            case "Watchers":
            {
                _ = plugin.Watchers;
                break;
            }
            case "Game get":
            {
                _ = plugin.Game;
                break;
            }
            case "Game set":
            {
                plugin.Game = null;
                break;
            }
            case "Memory":
            {
                _ = plugin.Memory;
                break;
            }
            case "Version":
            {
                _ = plugin.Version;
                break;
            }
            case "GetHash":
            {
                _ = plugin.GetHash();
                break;
            }
            case "GetMemorySize":
            {
                _ = plugin.GetMemorySize();
                break;
            }
            case "Watch":
            {
                _ = plugin.Watch<int>(IntPtr.Zero);
                break;
            }
            case "WatchFile":
            {
                _ = plugin.WatchFile("game.log");
                break;
            }
        }
    }

    private Process CurrentProcess()
    {
        var process = Process.GetCurrentProcess();
        _processes.Add(process);

        return process;
    }
}
