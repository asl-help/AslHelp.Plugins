using AslHelp.Engines;
using AslHelp.Plugins.Members;
using AslHelp.Plugins.Tests.Sample;
using AslHelp.Plugins.Watching;
using LiveSplit.ComponentUtil;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using FailAction = AslHelp.Memory.Watching.FailAction;

namespace AslHelp.Plugins.Tests;

public sealed class PluginBaseWatcherCheckTests
{
    private NativeBlocks _blocks = new();
    private Process? _game;
    private FakePlugin? _plugin;
    private TraceRecorder? _trace;

    [SetUp]
    public void SetUp()
    {
        _blocks = new();
        _game = Process.GetCurrentProcess();
        _plugin = new(new FakeScriptHost { Game = _game });
        _plugin.Initialize();
        _trace = new();
    }

    [TearDown]
    public void TearDown()
    {
        _plugin?.Shutdown();
        _trace?.Dispose();
        _game?.Dispose();
        _blocks.Dispose();
    }

    // The line is the message of Watcher.Error as it is, logged once.
    [Test]
    public void Update_ASourceWatcherThatFails_LogsTheReasonOnce()
    {
        FakeWatcherSource<int> source = new(1) { Error = new FakeError("The pointer is 0.") };
        _plugin!.Watchers["hp"] = source;
        Dictionary<string, object?> current = [];

        RunTicks(_plugin.Watchers, current, 200);

        Assert.That(WatcherLines("hp"), Is.EqualTo([(TraceEventType.Warning, "watcher hp: The pointer is 0.")]));
    }

    // ExceptionError compares the exception by reference, so each read gives a new error with the same message.
    [Test]
    public void Update_ANewErrorWithTheSameMessage_LogsTheReasonOnce()
    {
        FakeWatcherSource<int> source = new(1) { Error = ExceptionError.FromException(new InvalidOperationException("The pipe is closed.")) };
        _plugin!.Watchers["hp"] = source;
        Dictionary<string, object?> current = [];

        RunTicks(_plugin.Watchers, current, 1);
        source.Created[0].ReadError = ExceptionError.FromException(new InvalidOperationException("The pipe is closed."));
        RunTicks(_plugin.Watchers, current, 200);

        Assert.That(WatcherLines("hp").Select(static line => line.Text), Is.EqualTo(["watcher hp: The pipe is closed."]));
    }

    // The watcher logs inside its own update, so the line is there right after the update that failed.
    [Test]
    public void Update_AFailedRead_LogsInTheSameUpdate()
    {
        FakeWatcherSource<int> source = new(1) { Error = new FakeError("The pointer is 0.") };
        _plugin!.Watchers["hp"] = source;

        Update(1);

        Assert.That(WatcherLines("hp").Select(static line => line.Text), Is.EqualTo(["watcher hp: The pointer is 0."]));
    }

    // A watcher of a script list logs on its own update, so the log doesn't need PluginBase.Update().
    [Test]
    public void UpdateAll_AWatcherOfAScriptListThatFailsAndReadsAgain_LogsTheReasonOnceThenOk()
    {
        FakeWatcherSource<int> source = new(1) { Error = new FakeError("The pointer is 0.") };
        var watcher = _plugin!.Watch(source);
        watcher.Name = "hp";
        MemoryWatcherList watchers = [watcher];

        UpdateAll(watchers, 100);
        source.Created[0].ReadError = null;
        UpdateAll(watchers, 100);

        Assert.That(
            WatcherLines("hp"),
            Is.EqualTo([(TraceEventType.Warning, "watcher hp: The pointer is 0."), (TraceEventType.Information, "watcher hp: ok")]));
    }

    // A watcher without a name logs under its text, like the path of a chain.
    [Test]
    public void UpdateAll_AWatcherWithoutAName_LogsUnderItsText()
    {
        dynamic root = new MemberChain(SampleObject.CreateWorld().Path);
        MemoryWatcherList watchers = [_plugin!.Watch((IWatcherSource)root.Boss.Health)];

        UpdateAll(watchers, 2);

        Assert.That(
            WatcherLines("World.Boss.Health").Select(static line => line.Text),
            Is.EqualTo(["watcher World.Boss.Health: Can't read World.Boss.Health: World.Boss is null."]));
    }

    // An array watcher without a name logs under its text, which has the type, the length and the path of the array.
    [Test]
    public void UpdateAll_AnArrayWatcherWithoutANameThatFailsAndReadsAgain_LogsUnderItsText()
    {
        var root = _blocks.AllocatePointer(IntPtr.Zero);
        var watcher = _plugin!.WatchArray<int>(4, root, 8);
        MemoryWatcherList watchers = [watcher];

        UpdateAll(watchers, 100);
        Marshal.WriteIntPtr(root, _blocks.AllocateZeroed(24));
        UpdateAll(watchers, 100);

        string label = watcher.ToString();
        var lines = WatcherLines(label);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(label, Does.StartWith("Int32[4] at 0x"));
            Assert.That(lines.Select(static line => line.Type), Is.EqualTo([TraceEventType.Warning, TraceEventType.Information]));
            Assert.That(lines.Last().Text, Is.EqualTo($"watcher {label}: ok"));
        }
    }

    // DontUpdate still logs the reason and the script keeps the last good value.
    [Test]
    public void Update_AFailingWatcherWithDontUpdate_LogsTheReasonAndKeepsTheValue()
    {
        FakeWatcherSource<int> source = new(5);
        _plugin!.Watchers["hp"] = source;
        ((MemoryWatcher)_plugin.Watchers["hp"]).FailAction = MemoryWatcher.ReadFailAction.DontUpdate;
        Dictionary<string, object?> current = [];

        RunTicks(_plugin.Watchers, current, 1);
        source.Created[0].ReadError = new FakeError("The pointer is 0.");
        RunTicks(_plugin.Watchers, current, 2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(current["hp"], Is.EqualTo(5));
            Assert.That(WatcherLines("hp").Select(static line => line.Text), Is.EqualTo(["watcher hp: The pointer is 0."]));
        }
    }

    // A watcher starts with SetZeroOrNull, which clears the value and logs the reason once like DontUpdate.
    [Test]
    public void Update_AFailingWatcherWithSetZeroOrNull_LogsTheReasonAndClearsTheValue()
    {
        FakeWatcherSource<int> source = new(5);
        _plugin!.Watchers["hp"] = source;
        Dictionary<string, object?> current = [];

        RunTicks(_plugin.Watchers, current, 1);
        source.Created[0].ReadError = new FakeError("The pointer is 0.");
        RunTicks(_plugin.Watchers, current, 2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(current["hp"], Is.Null);
            Assert.That(WatcherLines("hp").Select(static line => line.Text), Is.EqualTo(["watcher hp: The pointer is 0."]));
        }
    }

    // A disabled watcher skips its reads and keeps the error of the last one, so it doesn't log ok.
    [Test]
    public void Update_AFailedWatcherThatIsDisabled_DoesntLogOk()
    {
        FakeWatcherSource<int> source = new(1) { Error = new FakeError("The pointer is 0.") };
        _plugin!.Watchers["hp"] = source;
        Dictionary<string, object?> current = [];

        RunTicks(_plugin.Watchers, current, 1);
        ((MemoryWatcher)_plugin.Watchers["hp"]).Enabled = false;
        source.Created[0].ReadError = null;
        RunTicks(_plugin.Watchers, current, 200);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(source.Created[0].Reads, Is.EqualTo(1));
            Assert.That(WatcherLines("hp").Select(static line => line.Text), Is.EqualTo(["watcher hp: The pointer is 0."]));
        }
    }

    // A null object on the way and then a missing member are 2 lines, each written once.
    [Test]
    public void Update_AReasonThatChanges_LogsTheNewReason()
    {
        FakeWatcherSource<int> source = new(1) { Error = new FakeError("The pointer is 0.") };
        _plugin!.Watchers["hp"] = source;
        Dictionary<string, object?> current = [];

        RunTicks(_plugin.Watchers, current, 2);
        source.Created[0].ReadError = new FakeError("The member is gone.");
        RunTicks(_plugin.Watchers, current, 200);

        Assert.That(
            WatcherLines("hp").Select(static line => line.Text),
            Is.EqualTo(["watcher hp: The pointer is 0.", "watcher hp: The member is gone."]));
    }

    // ok closes a failure in the log. A watcher that read from the start never writes it.
    [Test]
    public void Update_AFailedWatcherThatReadsAgain_LogsOk()
    {
        FakeWatcherSource<int> source = new(1) { Error = new FakeError("The pointer is 0.") };
        _plugin!.Watchers["hp"] = source;
        _plugin.Watchers["mp"] = new FakeWatcherSource<int>(2);
        Dictionary<string, object?> current = [];

        RunTicks(_plugin.Watchers, current, 2);
        source.Created[0].ReadError = null;
        RunTicks(_plugin.Watchers, current, 200);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                WatcherLines("hp"),
                Is.EqualTo([(TraceEventType.Warning, "watcher hp: The pointer is 0."), (TraceEventType.Information, "watcher hp: ok")]));
            Assert.That(WatcherLines("mp"), Is.Empty);
        }
    }

    // The watcher logs from Watcher.Error of its own watcher, so the source creates 1 watcher, which keeps the old value on a failure.
    [Test]
    public void Update_ASource_CreatesOnly1Watcher()
    {
        FakeWatcherSource<int> source = new(1) { Error = new FakeError("The pointer is 0.") };
        _plugin!.Watchers["hp"] = source;
        Dictionary<string, object?> current = [];

        RunTicks(_plugin.Watchers, current, 200);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(source.Created, Has.Count.EqualTo(1));
            Assert.That(source.Created[0].FailAction, Is.EqualTo(FailAction.KeepOld));
        }
    }

    // A LiveSplit watcher in Watchers doesn't log its failed reads.
    [Test]
    public void Update_ALiveSplitWatcherThatFails_DoesntLog()
    {
        _plugin!.Watchers["lives"] = new MemoryWatcher<int>(new IntPtr(0x10));
        Dictionary<string, object?> current = [];

        RunTicks(_plugin.Watchers, current, 200);

        Assert.That(WatcherLines("lives"), Is.Empty);
    }

    // A replaced source stops reading and the line has the reason of the new one.
    [Test]
    public void Update_ANameSetAgain_ChecksOnlyTheNewSource()
    {
        FakeWatcherSource<int> first = new(1) { Error = new FakeError("The pointer is 0.") };
        FakeWatcherSource<int> second = new(2) { Error = new FakeError("The member is gone.") };
        _plugin!.Watchers["hp"] = first;
        Dictionary<string, object?> current = [];
        RunTicks(_plugin.Watchers, current, 1);

        _plugin.Watchers["hp"] = second;
        RunTicks(_plugin.Watchers, current, 200);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first.Created[0].Reads, Is.EqualTo(1));
            Assert.That(WatcherLines("hp").Last().Text, Is.EqualTo("watcher hp: The member is gone."));
        }
    }

    // A source replaced by a LiveSplit watcher stops reading, so the old source doesn't log after the set.
    [Test]
    public void Update_ASourceReplacedByALiveSplitWatcher_StopsReadingTheSource()
    {
        FakeWatcherSource<int> source = new(1) { Error = new FakeError("The pointer is 0.") };
        _plugin!.Watchers["hp"] = source;
        Dictionary<string, object?> current = [];
        RunTicks(_plugin.Watchers, current, 1);

        _plugin.Watchers["hp"] = new MemoryWatcher<int>(_blocks.Allocate(BitConverter.GetBytes(5)));
        source.Created[0].ReadError = null;
        RunTicks(_plugin.Watchers, current, 200);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(source.Created[0].Reads, Is.EqualTo(1));
            Assert.That(WatcherLines("hp").Select(static line => line.Text), Is.EqualTo(["watcher hp: The pointer is 0."]));
        }
    }

    // 2 failing sources each get 1 line with their own reason.
    [Test]
    public void Update_2FailingSources_LogsEachReasonOnce()
    {
        _plugin!.Watchers["hp"] = new FakeWatcherSource<int>(1) { Error = new FakeError("The pointer is 0.") };
        _plugin.Watchers["mp"] = new FakeWatcherSource<int>(2) { Error = new FakeError("The member is gone.") };
        Dictionary<string, object?> current = [];

        RunTicks(_plugin.Watchers, current, 200);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(WatcherLines("hp").Select(static line => line.Text), Is.EqualTo(["watcher hp: The pointer is 0."]));
            Assert.That(WatcherLines("mp").Select(static line => line.Text), Is.EqualTo(["watcher mp: The member is gone."]));
        }
    }

    // exit {} drops the watchers, so a source of the old process doesn't read or get a line.
    [Test]
    public void Update_AfterExit_ChecksNothing()
    {
        FakeWatcherSource<int> source = new(1);
        _plugin!.Watchers["hp"] = source;
        Dictionary<string, object?> current = [];
        RunTicks(_plugin.Watchers, current, 1);

        _plugin.Exit();
        source.Created[0].ReadError = new FakeError("The pointer is 0.");
        Update(200);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(source.Created[0].Reads, Is.EqualTo(1));
            Assert.That(WatcherLines("hp"), Is.Empty);
        }
    }

    // 8 reading sources put the log check into the measured ticks. It measures like the steady state tests of PluginBaseTests.
    [Test]
    public void Update_WithSourceWatchersInTheSteadyState_AllocatesNothing()
    {
        const int Iterations = 1_000_000;

        for (int i = 0; i < 8; i++)
        {
            _plugin!.Watchers["value" + i] = new FakeWatcherSource<int>(1000 + i);
        }

        Dictionary<string, object?> current = [];
        var watchers = _plugin!.Watchers;

        AppDomain.MonitoringIsEnabled = true;
        RunTicks(watchers, current, 10);
        long allocated = long.MaxValue;
        for (int run = 0; run < 3; run++)
        {
            GC.Collect();
            long before = AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
            RunTicks(watchers, current, Iterations);
            GC.Collect();
            allocated = Math.Min(allocated, AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize - before);
        }

        Assert.That(allocated, Is.LessThan(Iterations));
    }

    // Boss is null at first, so the chain reports the null object once and ok once Boss is there.
    [Test]
    public void Update_AChainThatReadsLater_LogsTheReasonOnceThenOk()
    {
        var world = SampleObject.CreateWorld();
        dynamic root = new MemberChain(world.Path);
        _plugin!.Watchers["boss"] = root.Boss.Health;
        Dictionary<string, object?> current = [];

        RunTicks(_plugin.Watchers, current, 100);
        SampleObject boss = new("Boss", "Boss");
        boss.Members["Health"] = 500;
        world.Members["Boss"] = boss;
        RunTicks(_plugin.Watchers, current, 100);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(current["boss"], Is.EqualTo(500));
            Assert.That(
                WatcherLines("boss"),
                Is.EqualTo(
                [
                    (TraceEventType.Warning, "watcher boss: Can't read World.Boss.Health: World.Boss is null."),
                    (TraceEventType.Information, "watcher boss: ok"),
                ]));
        }
    }

    // A step doesn't read the game, so the 1st read after Boss is there logs the typo once as an error.
    [Test]
    public void Update_AChainWithAMemberTheClassDoesntHave_LogsOneErrorWithTheChainText()
    {
        var world = SampleObject.CreateWorld();
        dynamic root = new MemberChain(world.Path);
        MemoryWatcherList watchers = [_plugin!.Watch((IWatcherSource)root.Boss.Healht)];

        UpdateAll(watchers, 2);
        SampleObject boss = new("Boss", "Boss");
        boss.Members["Health"] = 500;
        world.Members["Boss"] = boss;
        UpdateAll(watchers, 100);

        Assert.That(
            WatcherLines("World.Boss.Healht"),
            Is.EqualTo(
            [
                (TraceEventType.Warning, "watcher World.Boss.Healht: Can't read World.Boss.Healht: World.Boss is null."),
                (TraceEventType.Error, "watcher World.Boss.Healht: Boss doesn't have a member Healht."),
            ]));
    }

    private void Update(int count)
    {
        for (int i = 0; i < count; i++)
        {
            _plugin!.Update();
        }
    }

    private void UpdateAll(MemoryWatcherList watchers, int count)
    {
        for (int i = 0; i < count; i++)
        {
            watchers.UpdateAll(_game!);
        }
    }

    private void RunTicks(WatcherRegistry watchers, Dictionary<string, object?> current, int count)
    {
        for (int i = 0; i < count; i++)
        {
            _plugin!.Update();
            watchers.MapTo(current);
        }
    }

    // Cut the level and the game name, so a test compares the text of the plugin.
    private (TraceEventType Type, string Text)[] WatcherLines(string name)
    {
        string label = "watcher " + name + ": ";

        return
        [
            .. _trace!.Lines
                .Where(line => line.Line.Contains(label))
                .Select(line => (line.Type, line.Line.Substring(line.Line.IndexOf(label, StringComparison.Ordinal)))),
        ];
    }
}
