using AslHelp.Logging;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace AslHelp.Plugins.Tests;

// Count the calls in a child process, because a patch suspends every thread of the process it goes into.
public sealed class PluginBaseFunctionTests
{
    private readonly List<FunctionChild> _children = [];

    private string _folder = "";
    private FakeScriptHost _host = new();
    private FakePlugin? _plugin;
    private TraceRecorder? _trace;
    private string _x64Path = "";
    private string _x86Path = "";

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _folder = Path.Combine(Path.GetTempPath(), "AslHelp.Plugins.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
        _x64Path = FunctionChild.Compile(_folder, "x64");
        _x86Path = FunctionChild.Compile(_folder, "x86");
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        Directory.Delete(_folder, recursive: true);
    }

    [SetUp]
    public void SetUp()
    {
        _host = new();
        _plugin = new(_host);
        _plugin.Initialize(new { logLevel = LogLevel.Debug });
        _trace = new();
    }

    [TearDown]
    public void TearDown()
    {
        _plugin?.Shutdown();
        _trace?.Dispose();

        foreach (var child in _children)
        {
            child.Dispose();
        }

        _children.Clear();
    }

    // The 1st update patches the function, so it isn't a change. The next update sees the calls since then. The script checks
    // function.Calls.Changed, which only works when Calls returns the same watcher each time.
    [Test]
    public void Calls_AFunctionInAModule_CountsTheCallsOfTheGame()
    {
        var child = Connect(_x64Path);
        var function = _plugin!.GetFunction("FunctionChild-x64.exe", FunctionChild.EntryOffset);
        _plugin.Watchers["saves"] = function.Calls;

        _plugin.Update();
        bool changedAtThePatch = function.Calls.Changed;
        child.Call(child.Entry, 3);
        _plugin.Update();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(changedAtThePatch, Is.False);
            Assert.That(function.Calls.Current, Is.EqualTo(3));
            Assert.That(function.Calls.Old, Is.Zero);
            Assert.That(function.Calls.Changed, Is.True);
            Assert.That(_trace!.Texts, Has.One.EqualTo("[dbug] [asl-help] patched function: FunctionChild-x64.exe+0xF00"));
        }
    }

    // A 64-bit LiveSplit counts the calls of a 32-bit game and restores its code too.
    [Test]
    public void Calls_InA32BitChild_CountsTheCalls()
    {
        var child = Connect(_x86Path);
        var calls = _plugin!.GetFunction(FunctionChild.EntryOffset).Calls;
        _plugin.Watchers["saves"] = calls;

        _plugin.Update();
        child.Call(child.Entry, 3);
        _plugin.Update();
        _plugin.Exit();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(calls.Current, Is.EqualTo(3));
            Assert.That(child.ReadCode(child.Entry), Is.EqualTo(FunctionCode.Bytes));
        }
    }

    // Only an update patches, so init {} can get a function that the script doesn't watch.
    [Test]
    public void GetFunction_WithoutAnUpdate_LeavesTheCodeAlone()
    {
        var child = Connect(_x64Path);

        _plugin!.Watchers["saves"] = _plugin.GetFunction(child.Entry).Calls;
        byte[] beforeUpdate = child.ReadCode(child.Entry);
        _plugin.Update();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(beforeUpdate, Is.EqualTo(FunctionCode.Bytes));
            Assert.That(child.ReadCode(child.Entry), Is.Not.EqualTo(FunctionCode.Bytes));
        }
    }

    // The log shows the offset the way a script writes it. long.MinValue has its own case, because its positive value doesn't fit a long.
    [TestCase(0x10, "+0x10")]
    [TestCase(-0x10, "-0x10")]
    [TestCase(long.MinValue, "-0x8000000000000000")]
    public void ToString_AnOffsetInAModule_HasTheSignOfTheOffset(long baseOffset, string expected)
    {
        _ = Connect(_x64Path);

        Assert.That(_plugin!.GetFunction(baseOffset).ToString(), Is.EqualTo("FunctionChild-x64.exe" + expected));
    }

    // Both forms find the same entry, so the 2nd watcher doesn't add a jump of its own.
    [Test]
    public void Calls_ModuleOffsetAndAddressOfOneFunction_ShareOnePatch()
    {
        var child = Connect(_x64Path);
        var byModule = _plugin!.GetFunction(_plugin.Memory.MainModule, FunctionChild.EntryOffset).Calls;
        var byAddress = _plugin.GetFunction(child.Entry).Calls;

        _plugin.Watchers["module"] = byModule;
        _plugin.Update();
        byte[] patched = child.ReadCode(child.Entry);
        _plugin.Watchers["address"] = byAddress;
        _plugin.Update();
        byte[] patchedAgain = child.ReadCode(child.Entry);
        child.Call(child.Entry, 2);
        _plugin.Update();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(patched, Is.Not.EqualTo(FunctionCode.Bytes));
            Assert.That(patchedAgain, Is.EqualTo(patched));
            Assert.That(byModule.Current, Is.EqualTo(2));
            Assert.That(byAddress.Current, Is.EqualTo(2));
            Assert.That(_trace!.Texts, Has.One.Contains("patched function: "));
        }
    }

    // An IntPtr from a signed 32-bit number has its upper half set, which isn't part of a 32-bit address.
    [Test]
    public void Calls_ASignExtended32BitAddress_SharesThePatch()
    {
        var child = Connect(_x86Path);
        var calls = _plugin!.GetFunction(child.Entry).Calls;
        var extended = _plugin.GetFunction(new IntPtr(child.Entry.ToInt64() | unchecked((long)0xFFFFFFFF00000000)));

        _plugin.Watchers["calls"] = calls;
        _plugin.Update();
        byte[] patched = child.ReadCode(child.Entry);
        _plugin.Watchers["extended"] = extended.Calls;
        _plugin.Update();
        child.Call(child.Entry, 2);
        _plugin.Update();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(extended.ToString(), Is.EqualTo("0x" + child.Entry.ToString("X")));
            Assert.That(child.ReadCode(child.Entry), Is.EqualTo(patched));
            Assert.That(calls.Current, Is.EqualTo(2));
            Assert.That(extended.Calls.Current, Is.EqualTo(2));
        }
    }

    // The new watcher goes on with the same count, so a script that runs init {} again doesn't see a call.
    [Test]
    public void Calls_AReplacedWatcher_KeepsThePatchAndTheCount()
    {
        var child = Connect(_x64Path);
        _plugin!.Watchers["saves"] = _plugin.GetFunction(child.Entry).Calls;
        _plugin.Update();
        byte[] patched = child.ReadCode(child.Entry);
        child.Call(child.Entry, 3);

        var calls = _plugin.GetFunction(child.Entry).Calls;
        _plugin.Watchers["saves"] = calls;
        _plugin.Update();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(child.ReadCode(child.Entry), Is.EqualTo(patched));
            Assert.That(calls.Current, Is.EqualTo(3));
            Assert.That(calls.Changed, Is.False);
        }
    }

    // Code that isn't mapped yet can still load, so each update reads the entry again until it works.
    [Test]
    public void Calls_AnUnreadableEntry_TriesAgainOnTheNextUpdate()
    {
        var child = Connect(_x64Path);
        var function = _plugin!.GetFunction(child.ReservedEntry);
        _plugin.Watchers["saves"] = function.Calls;

        _plugin.Update();
        _plugin.Update();
        long unreadable = function.Calls.Current;
        child.Commit();
        _plugin.Update();
        child.Call(child.ReservedEntry, 2);
        _plugin.Update();

        var lines = _trace!.LinesFrom("watcher saves: ");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(unreadable, Is.Zero);
            Assert.That(function.Calls.Current, Is.EqualTo(2));
            Assert.That(lines.Select(static line => line.Type), Is.EqualTo([TraceEventType.Warning, TraceEventType.Information]));
            Assert.That(lines.First().Text, Does.StartWith($"watcher saves: '{function}' can't be read: "));
            Assert.That(lines.Last().Text, Is.EqualTo("watcher saves: ok"));
        }
    }

    // Each try allocates memory in the game, so a function that failed once isn't patched later, even when its code gets longer.
    [Test]
    public void Calls_AFunctionThatCannotBePatched_KeepsTheErrorForTheProcess()
    {
        var child = Connect(_x64Path);
        var function = _plugin!.GetFunction(FunctionChild.EntryOffset);
        _plugin.Watchers["saves"] = function.Calls;
        child.WriteCode(child.Entry, 0xC3, 0x53);

        _plugin.Update(3);
        child.WriteCode(child.Entry, FunctionCode.Bytes);
        _plugin.Update(3);

        var lines = _trace!.LinesFrom("watcher saves: ");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(child.ReadCode(child.Entry), Is.EqualTo(FunctionCode.Bytes));
            Assert.That(function.Calls.Current, Is.Zero);
            Assert.That(function.Calls.Changed, Is.False);
            Assert.That(lines.Select(static line => line.Type), Is.EqualTo([TraceEventType.Warning]));
            Assert.That(
                lines.Select(static line => line.Text),
                Has.All.StartsWith("watcher saves: 'FunctionChild-x64.exe+0xF00' can't be patched: "));
        }
    }

    // A script that ignores the result of TryScan passes 0, which logs like any other address that can't be read.
    [Test]
    public void Calls_AtAddress0_LogsTheReasonOnce()
    {
        _ = Connect(_x64Path);
        var calls = _plugin!.GetFunction(IntPtr.Zero).Calls;
        _plugin.Watchers["saves"] = calls;

        _plugin.Update(3);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(calls.Current, Is.Zero);
            Assert.That(calls.Changed, Is.False);
            Assert.That(
                _trace!.LinesFrom("watcher saves: ").Select(static line => line.Text),
                Has.One.StartsWith("watcher saves: '0x0' can't be read: "));
        }
    }

    // The game goes on without the plugin, so Exit(), Shutdown() and Game = null each put the original code back.
    [TestCase("Exit")]
    [TestCase("Shutdown")]
    [TestCase("Game")]
    public void Member_AfterAPatch_RestoresTheCode(string member)
    {
        var child = Connect(_x64Path);
        _plugin!.Watchers["saves"] = _plugin.GetFunction(child.Entry).Calls;
        _plugin.Update();
        byte[] patched = child.ReadCode(child.Entry);

        switch (member)
        {
            case "Exit":
            {
                _plugin.Exit();
                break;
            }
            case "Shutdown":
            {
                _plugin.Shutdown();
                break;
            }
            case "Game":
            {
                _plugin.Game = null;
                _plugin.Update();
                break;
            }
        }

        child.Call(child.Entry, 1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(patched, Is.Not.EqualTo(FunctionCode.Bytes));
            Assert.That(child.ReadCode(child.Entry), Is.EqualTo(FunctionCode.Bytes));
        }
    }

    // The check for an exited game throws for a disposed Process. The plugin restores the code anyway, because the game can still run.
    [Test]
    public void Exit_AfterTheScriptDisposedTheProcess_RestoresTheCode()
    {
        var child = Connect(_x64Path);
        _host.Game = Process.GetProcessById(child.Process.Id);
        _plugin!.Watchers["saves"] = _plugin.GetFunction(child.Entry).Calls;
        _plugin.Update();
        byte[] patched = child.ReadCode(child.Entry);

        _host.Game.Dispose();
        _plugin.Exit();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(patched, Is.Not.EqualTo(FunctionCode.Bytes));
            Assert.That(child.ReadCode(child.Entry), Is.EqualTo(FunctionCode.Bytes));
        }
    }

    // The code of the game is gone with the process, so a restore would only log a failed read for each function.
    [Test]
    public void Exit_AfterTheGameExited_LogsNoWarning()
    {
        var child = Connect(_x64Path);
        _plugin!.Watchers["saves"] = _plugin.GetFunction(child.Entry).Calls;
        _plugin.Update();
        byte[] patched = child.ReadCode(child.Entry);

        LiveSplitFolder.Stop(child.Process);
        _plugin.Exit();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(patched, Is.Not.EqualTo(FunctionCode.Bytes));
            Assert.That(_trace!.Lines.Where(static line => line.Type == TraceEventType.Warning), Is.Empty);
        }
    }

    // A function belongs to 1 process, also when the plugin didn't patch it there. The next process has the same function at the
    // same offset, which stays as it is.
    [TestCase(false)]
    [TestCase(true)]
    public void Calls_AfterTheProcessChanged_DoesNotPatchTheNextProcess(bool isPatched)
    {
        var child = Connect(_x64Path);
        var calls = _plugin!.GetFunction(FunctionChild.EntryOffset).Calls;
        if (isPatched)
        {
            _plugin.Watchers["saves"] = calls;
            _plugin.Update();
            child.Call(child.Entry, 3);
            _plugin.Update();
        }

        var next = Connect(_x64Path);
        _plugin.Watchers["saves"] = calls;
        _plugin.Update(3);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(child.ReadCode(child.Entry), Is.EqualTo(FunctionCode.Bytes));
            Assert.That(next.ReadCode(next.Entry), Is.EqualTo(FunctionCode.Bytes));
            Assert.That(calls.Current, Is.EqualTo(isPatched ? 3 : 0));
            Assert.That(
                _trace!.LinesFrom("watcher saves: ").Select(static line => line.Text),
                Has.One.Contains("The handle to the process is closed."));
        }
    }

    // The game calls the function on 4 threads during the patch, the reads and the restore. The count only goes up.
    [TestCase("x64")]
    [TestCase("x86")]
    public void Calls_WhileTheGameCallsTheFunction_OnlyGoesUp(string platform)
    {
        var child = Connect(platform == "x64" ? _x64Path : _x86Path);
        var calls = _plugin!.GetFunction(child.Entry).Calls;
        _plugin.Watchers["saves"] = calls;

        child.StartCalls(child.Entry);
        bool dropped = false;
        bool reached = SpinWait.SpinUntil(
            () =>
            {
                _plugin.Update();
                dropped |= calls.Current < calls.Old;

                return calls.Current > 100_000;
            },
            TimeSpan.FromMinutes(1));
        child.StopCalls();
        _plugin.Update();
        long stopped = calls.Current;
        child.Call(child.Entry, 1000);
        _plugin.Update();

        child.StartCalls(child.Entry);
        _plugin.Exit();
        child.StopCalls();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(reached, Is.True);
            Assert.That(dropped, Is.False);
            Assert.That(calls.Current, Is.EqualTo(stopped + 1000));
            Assert.That(child.ReadCode(child.Entry), Is.EqualTo(FunctionCode.Bytes));
        }
    }

    // The jump needs exactly the 5 bytes of the function and the next page isn't mapped.
    [Test]
    public void Calls_A5ByteFunctionAtTheEndOfItsPage_CountsTheCalls()
    {
        // xor eax, eax, 2 nops and ret.
        byte[] code = [0x31, 0xC0, 0x90, 0x90, 0xC3];

        var child = Connect(_x64Path);
        child.Commit();
        var entry = child.ReservedEntry + 0x1000 - code.Length;
        child.WriteCode(entry, code);

        // Jump to the entry, because .NET Framework crashes on a delegate of a function this close to the end of its page.
        child.WriteCode(child.ReservedEntry, 0xE9, 0xF6, 0x0F, 0x00, 0x00);
        var calls = _plugin!.GetFunction(entry).Calls;
        _plugin.Watchers["saves"] = calls;

        _plugin.Update();
        child.Call(child.ReservedEntry, 3);
        _plugin.Update();

        Assert.That(calls.Current, Is.EqualTo(3));
    }

    // Each watcher logs the kept error under its own name, so the log shows every watcher that stays at 0.
    [Test]
    public void Calls_TwoWatchersOfAFunctionThatCannotBePatched_LogOnceEach()
    {
        var child = Connect(_x64Path);
        child.WriteCode(child.Entry, 0xC3, 0x53);
        _plugin!.Watchers["saves"] = _plugin.GetFunction(FunctionChild.EntryOffset).Calls;
        _plugin.Watchers["loads"] = _plugin.GetFunction(child.Entry).Calls;

        _plugin.Update(3);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_trace!.LinesFrom("watcher saves: "), Has.Length.EqualTo(1));
            Assert.That(_trace!.LinesFrom("watcher loads: "), Has.Length.EqualTo(1));
        }
    }

    // The round updates the watcher once, so the 2nd name doesn't clear the change that the 1st one found.
    [Test]
    public void Calls_OneWatcherUnderTwoNames_KeepsItsChange()
    {
        var child = Connect(_x64Path);
        var function = _plugin!.GetFunction(child.Entry);
        _plugin.Watchers["saves"] = function.Calls;
        _plugin.Watchers["loads"] = function.Calls;

        _plugin.Update();
        child.Call(child.Entry, 1);
        _plugin.Update();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(function.Calls.Changed, Is.True);
            Assert.That(function.Calls.Old, Is.Zero);
            Assert.That(function.Calls.Current, Is.EqualTo(1));
        }
    }

    // A disabled watcher doesn't read, so it doesn't patch either. A reset clears the value but not the count in the game.
    [Test]
    public void Calls_ADisabledAndThenResetWatcher_PatchesOnceAndSeesNoCall()
    {
        var child = Connect(_x64Path);
        var calls = _plugin!.GetFunction(child.Entry).Calls;
        _plugin.Watchers["saves"] = calls;

        calls.Enabled = false;
        _plugin.Update();
        byte[] disabled = child.ReadCode(child.Entry);
        calls.Enabled = true;
        _plugin.Update();
        child.Call(child.Entry, 3);
        _plugin.Update();
        _plugin.Watchers.ResetAll();
        _plugin.Update();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(disabled, Is.EqualTo(FunctionCode.Bytes));
            Assert.That(calls.Current, Is.EqualTo(3));
            Assert.That(calls.Changed, Is.False);
        }
    }

    // LiveSplit can still have the process right after it exited and a count that drops to 0 then would look like a call.
    [Test]
    public void Calls_AfterTheGameExited_KeepsTheCount()
    {
        var child = Connect(_x64Path);
        var calls = _plugin!.GetFunction(child.Entry).Calls;
        _plugin.Watchers["saves"] = calls;
        _plugin.Update();
        child.Call(child.Entry, 3);
        _plugin.Update();

        LiveSplitFolder.Stop(child.Process);
        _plugin.Update(3);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(calls.Current, Is.EqualTo(3));
            Assert.That(calls.Changed, Is.False);
            Assert.That(_trace!.LinesFrom("watcher saves: "), Has.Length.EqualTo(1));
        }
    }

    // A script can keep a watcher past Exit() in a list of its own. Only a function from after Exit() patches the game again.
    [Test]
    public void GetFunction_AfterExitOfARunningGame_CountsFromZeroAgain()
    {
        var child = Connect(_x64Path);
        var kept = _plugin!.GetFunction(child.Entry).Calls;
        _ = kept.Update(child.Process);
        child.Call(child.Entry, 3);
        _ = kept.Update(child.Process);

        _plugin.Exit();
        _ = kept.Update(child.Process);
        byte[] afterExit = child.ReadCode(child.Entry);
        var calls = _plugin.GetFunction(child.Entry).Calls;
        _ = calls.Update(child.Process);
        child.Call(child.Entry, 2);
        _ = calls.Update(child.Process);
        _ = kept.Update(child.Process);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(afterExit, Is.EqualTo(FunctionCode.Bytes));
            Assert.That(calls.Current, Is.EqualTo(2));
            Assert.That(kept.Current, Is.EqualTo(3));
            Assert.That(kept.Changed, Is.False);
        }
    }

    // LiveSplit runs init {} again after an exception, so a script finds a module that loads later.
    [Test]
    public void GetFunction_WithoutTheGameOrTheModule_Throws()
    {
        Assert.That(() => _plugin!.GetFunction(IntPtr.Zero), Throws.InvalidOperationException);

        _ = Connect(_x64Path);

        Assert.That(() => _plugin!.GetFunction("missing.dll", 0x10), Throws.InvalidOperationException);
        Assert.That(() => _plugin!.GetFunction((PluginModule)null!, 0x10), Throws.ArgumentNullException);
    }

    // 2 scripts of a layout can watch the same function. The function still runs when the 1st script shuts down first, but it stays
    // patched, because the 2nd session puts back the jump of the 1st.
    [Test]
    public void Calls_TwoPluginsOnOneFunction_CountOnTheirOwn()
    {
        var child = Connect(_x64Path);
        FakePlugin other = new(new() { Game = child.Process });
        other.Initialize();
        var calls = _plugin!.GetFunction(child.Entry).Calls;
        var otherCalls = other.GetFunction(child.Entry).Calls;

        _ = calls.Update(child.Process);
        child.Call(child.Entry, 1);
        _ = otherCalls.Update(child.Process);
        child.Call(child.Entry, 2);
        _ = calls.Update(child.Process);
        _plugin.Shutdown();
        child.Call(child.Entry, 4);
        _ = otherCalls.Update(child.Process);
        other.Shutdown();
        child.Call(child.Entry, 8);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(calls.Current, Is.EqualTo(3));
            Assert.That(otherCalls.Current, Is.EqualTo(6));
            Assert.That(child.ReadCode(child.Entry), Is.Not.EqualTo(FunctionCode.Bytes));
        }
    }

    // Script updates run many times per second, so neither the count nor the kept error of a function allocates.
    [Test]
    public void Update_WithACallWatcherInTheSteadyState_AllocatesNothing()
    {
        const int Iterations = 1_000_000;

        var child = Connect(_x64Path);
        child.Commit();
        child.WriteCode(child.ReservedEntry, 0xC3, 0x53);
        _plugin!.Watchers["patched"] = _plugin.GetFunction(child.Entry).Calls;
        _plugin.Watchers["failed"] = _plugin.GetFunction(child.ReservedEntry).Calls;

        AppDomain.MonitoringIsEnabled = true;
        _plugin.Update(10);
        long allocated = long.MaxValue;
        for (int run = 0; run < 3; run++)
        {
            long before = AllocationMonitor.ReadBytes();
            _plugin.Update(Iterations);
            allocated = Math.Min(allocated, AllocationMonitor.ReadBytes() - before);
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(allocated, Is.LessThan(Iterations));
            Assert.That(child.ReadCode(child.Entry), Is.Not.EqualTo(FunctionCode.Bytes));
            Assert.That(_trace!.LinesFrom("watcher failed: "), Has.Length.EqualTo(1));
        }
    }

    private FunctionChild Connect(string path)
    {
        var child = FunctionChild.Start(path);
        _children.Add(child);
        _host.Game = child.Process;

        return child;
    }
}
