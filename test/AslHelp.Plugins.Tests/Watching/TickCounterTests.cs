using AslHelp.Plugins.Watching;
using LiveSplit.ComponentUtil;
using NUnit.Framework;
using System.Diagnostics;

namespace AslHelp.Plugins.Tests.Watching;

public sealed class TickCounterTests
{
    private Process? _game;
    private FakePlugin? _plugin;

    [SetUp]
    public void SetUp()
    {
        _game = Process.GetCurrentProcess();
        _plugin = new(new FakeScriptHost { Game = _game });
        _plugin.Initialize();
    }

    [TearDown]
    public void TearDown()
    {
        _plugin?.Shutdown();
        _game?.Dispose();
    }

    // The round that ended only blocks the 1st update after it, so a watcher of that round reads again on the 2nd.
    [Test]
    public void Begin_AfterARoundThatEnded_SkipsOnceThenReads()
    {
        TickCounter ticks = new();
        long round = -1;

        ticks.BeginRound();
        bool inRound = ticks.Begin(ref round);
        ticks.EndRound();
        bool first = ticks.Begin(ref round);
        bool second = ticks.Begin(ref round);

        Assert.That((inRound, first, second), Is.EqualTo((true, false, true)));
    }

    // A watcher added twice to the list updates once per round.
    [Test]
    public void Begin_TwiceInTheSameRound_ReadsOnce()
    {
        TickCounter ticks = new();
        long round = -1;

        ticks.BeginRound();
        bool first = ticks.Begin(ref round);
        bool second = ticks.Begin(ref round);
        ticks.EndRound();

        Assert.That((first, second), Is.EqualTo((true, false)));
    }

    // init {} can call PluginBase.Update() once and update {} only UpdateAll, so the watcher doesn't stay at the value of that round.
    [Test]
    public void UpdateAll_AfterASinglePluginUpdate_GetsTheNewValue()
    {
        FakeWatcherSource<int> source = new(1);
        _plugin!.Watchers["hp"] = source;
        var watcher = (MemoryWatcher)_plugin.Watchers["hp"];
        MemoryWatcherList watchers = [watcher];
        _plugin.Update();

        source.Created[0].Value = 2;
        for (int i = 0; i < 3; i++)
        {
            watchers.UpdateAll(_game!);
        }

        Assert.That(watcher.Current, Is.EqualTo(2));
    }

    // PluginBase.Update() and then UpdateAll on every tick still read once per tick.
    [Test]
    public void UpdateAll_AfterPluginUpdateOnEveryTick_ReadsOncePerTick()
    {
        const int Ticks = 100;

        FakeWatcherSource<int> source = new(1);
        _plugin!.Watchers["hp"] = source;
        MemoryWatcherList watchers = [(MemoryWatcher)_plugin.Watchers["hp"]];

        for (int i = 0; i < Ticks; i++)
        {
            _plugin.Update();
            watchers.UpdateAll(_game!);
        }

        Assert.That(source.Created[0].Reads, Is.EqualTo(Ticks));
    }
}
