using AslHelp.Memory.Watching;
using AslHelp.Plugins.Members;
using AslHelp.Plugins.Tests.Sample;
using AslHelp.Plugins.Watching;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace AslHelp.Plugins.Tests;

public sealed class PluginBaseWatcherCheckTests
{
    private FakePlugin? _plugin;
    private TraceRecorder? _trace;

    [SetUp]
    public void SetUp()
    {
        _plugin = new(new FakeScriptHost());
        _plugin.Initialize();
        _trace = new();
    }

    [TearDown]
    public void TearDown()
    {
        _plugin?.Shutdown();
        _trace?.Dispose();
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
        FakeWatcherSource<int> source = new(1) { Error = new ExceptionError(new InvalidOperationException("The pipe is closed.")) };
        _plugin!.Watchers["hp"] = source;
        Dictionary<string, object?> current = [];

        RunTicks(_plugin.Watchers, current, 1);
        source.Created[0].ReadError = new ExceptionError(new InvalidOperationException("The pipe is closed."));
        RunTicks(_plugin.Watchers, current, 200);

        Assert.That(WatcherLines("hp").Select(static line => line.Text), Is.EqualTo(["watcher hp: The pipe is closed."]));
    }

    // The check only looks at the latest read, so a watcher nobody uses doesn't read and doesn't log ok.
    [Test]
    public void Update_ASourceWatcherNobodyReads_DoesntReadOrLog()
    {
        FakeWatcherSource<int> source = new(1) { Error = new FakeError("The pointer is 0.") };
        _plugin!.Watchers["hp"] = source;

        Update(200);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(source.Created[0].Reads, Is.Zero);
            Assert.That(WatcherLines("hp"), Is.Empty);
        }
    }

    // The check runs on every update, so a failed read of MapTo shows up on the next one.
    [Test]
    public void Update_AfterAFailedRead_LogsTheReason()
    {
        FakeWatcherSource<int> source = new(1) { Error = new FakeError("The pointer is 0.") };
        _plugin!.Watchers["hp"] = source;
        Dictionary<string, object?> current = [];

        RunTicks(_plugin.Watchers, current, 1);
        int linesAfterRead = WatcherLines("hp").Length;
        Update(1);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(linesAfterRead, Is.Zero);
            Assert.That(WatcherLines("hp").Select(static line => line.Text), Is.EqualTo(["watcher hp: The pointer is 0."]));
        }
    }

    // KeepOld still has an Error, so the check logs the reason and the script keeps the last good value.
    [Test]
    public void Update_AFailingWatcherWithKeepOld_LogsTheReasonAndKeepsTheValue()
    {
        FakeWatcherSource<int> source = new(5);
        _plugin!.Watchers["hp"] = source;
        var watcher = source.Created[0];
        Dictionary<string, object?> current = [];

        RunTicks(_plugin.Watchers, current, 1);
        watcher.FailAction = FailAction.KeepOld;
        watcher.ReadError = new FakeError("The pointer is 0.");
        RunTicks(_plugin.Watchers, current, 2);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(current["hp"], Is.EqualTo(5));
            Assert.That(WatcherLines("hp").Select(static line => line.Text), Is.EqualTo(["watcher hp: The pointer is 0."]));
        }
    }

    // Throw sets Error before the read throws, so the check logs the reason of the read that threw.
    [Test]
    public void Update_AFailingWatcherWithThrow_LogsTheReason()
    {
        FakeWatcherSource<int> source = new(1) { Error = new FakeError("The pointer is 0.") };
        _plugin!.Watchers["hp"] = source;
        source.Created[0].FailAction = FailAction.Throw;
        Dictionary<string, object?> current = [];

        _plugin.Update();
        Assert.That(() => _plugin.Watchers.MapTo(current), Throws.InvalidOperationException);
        Update(1);

        Assert.That(WatcherLines("hp"), Is.EqualTo([(TraceEventType.Warning, "watcher hp: The pointer is 0.")]));
    }

    // A disabled watcher skips its reads and keeps the error of the last one, so the check doesn't log ok for it.
    [Test]
    public void Update_AFailedWatcherThatIsDisabled_DoesntLogOk()
    {
        FakeWatcherSource<int> source = new(1) { Error = new FakeError("The pointer is 0.") };
        _plugin!.Watchers["hp"] = source;
        var watcher = source.Created[0];
        Dictionary<string, object?> current = [];

        RunTicks(_plugin.Watchers, current, 1);
        watcher.Enabled = false;
        watcher.ReadError = null;
        RunTicks(_plugin.Watchers, current, 200);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(watcher.Reads, Is.EqualTo(1));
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

    // The check reads Watcher.Error of the watcher the script got, so the source doesn't create a 2nd one and FailAction stays Clear.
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
            Assert.That(source.Created[0].FailAction, Is.EqualTo(FailAction.Clear));
        }
    }

    // Only the watcher of a source gets a check, so a watcher set as it is doesn't.
    [Test]
    public void Update_AWatcherSetAsAWatcher_IsntChecked()
    {
        _plugin!.Watchers["hp"] = new FakeWatcher<int>(new ZeroTicks()) { ReadError = new FakeError("The pointer is 0.") };
        Dictionary<string, object?> current = [];

        RunTicks(_plugin.Watchers, current, 200);

        Assert.That(WatcherLines("hp"), Is.Empty);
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

    // A source replaced by a plain watcher drops its check, so the old source doesn't read or log after the set.
    [Test]
    public void Update_ASourceReplacedByAWatcher_StopsCheckingTheSource()
    {
        FakeWatcherSource<int> source = new(1) { Error = new FakeError("The pointer is 0.") };
        _plugin!.Watchers["hp"] = source;
        Dictionary<string, object?> current = [];
        RunTicks(_plugin.Watchers, current, 1);
        Update(1);

        _plugin.Watchers["hp"] = new FakeWatcher<int>(new ZeroTicks());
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

    // exit {} drops the checks with the watchers, so the failed read of an old source doesn't get a line.
    [Test]
    public void Update_AfterExit_ChecksNothing()
    {
        FakeWatcherSource<int> source = new(1) { Error = new FakeError("The pointer is 0.") };
        _plugin!.Watchers["hp"] = source;
        Dictionary<string, object?> current = [];
        RunTicks(_plugin.Watchers, current, 1);

        _plugin.Exit();
        Update(200);

        Assert.That(WatcherLines("hp"), Is.Empty);
    }
    // 8 reading sources put the check into the measured ticks. It measures like the steady state tests of PluginBaseTests.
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

    private void Update(int count)
    {
        for (int i = 0; i < count; i++)
        {
            _plugin!.Update();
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

file sealed class ZeroTicks : ITickCounter
{
    public long Value => 0;
}
