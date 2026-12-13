using AslHelp.Plugins.Timing;
using LiveSplit.Model;
using NUnit.Framework;
using System;

namespace AslHelp.Plugins.Tests.Timing;

public sealed class PluginTimerTests
{
    private FakeScriptHost _host = new();
    private FakePlugin? _plugin;

    [SetUp]
    public void SetUp()
    {
        _host = new();
        _plugin = new(_host);
    }

    // Each call of the script makes exactly its call on the timer of LiveSplit.
    [TestCase("Start", "Start")]
    [TestCase("Split", "Split")]
    [TestCase("Skip", "SkipSplit")]
    [TestCase("Undo", "UndoSplit")]
    [TestCase("Reset", "Reset")]
    [TestCase("UndoAllPauses", "UndoAllPauses")]
    [TestCase("InitializeGameTime", "InitializeGameTime")]
    public void Timer_EachCall_ReachesTheHostTimer(string call, string hostCall)
    {
        _plugin!.Initialize();
        var timer = _plugin.Timer;

        typeof(PluginTimer).GetMethod(call, Type.EmptyTypes)!.Invoke(timer, null);

        Assert.That(_host.Timer.Calls, Is.EqualTo([hostCall]));
    }

    // Pause of LiveSplit toggles, so a paused timer must not resume.
    [TestCase(TimerPhase.Running, 1)]
    [TestCase(TimerPhase.Paused, 0)]
    [TestCase(TimerPhase.NotRunning, 0)]
    public void TimerPause_InAPhase_PausesOnlyARunningTimer(TimerPhase phase, int calls)
    {
        _plugin!.Initialize();
        _host.Timer.Phase = phase;

        _plugin.Timer.Pause();

        Assert.That(_host.Timer.Calls, Has.Count.EqualTo(calls));
    }

    // Resume also uses the toggle, so only a paused timer gets the call.
    [TestCase(TimerPhase.Running, 0)]
    [TestCase(TimerPhase.Paused, 1)]
    [TestCase(TimerPhase.Ended, 0)]
    public void TimerResume_InAPhase_ResumesOnlyAPausedTimer(TimerPhase phase, int calls)
    {
        _plugin!.Initialize();
        _host.Timer.Phase = phase;

        _plugin.Timer.Resume();

        Assert.That(_host.Timer.Calls, Has.Count.EqualTo(calls));
    }

    // A script gets the name of the phase of LiveSplit as a string.
    [TestCase(TimerPhase.NotRunning, "NotRunning")]
    [TestCase(TimerPhase.Running, "Running")]
    [TestCase(TimerPhase.Paused, "Paused")]
    [TestCase(TimerPhase.Ended, "Ended")]
    public void TimerPhase_EveryPhase_GivesItsName(TimerPhase phase, string name)
    {
        _plugin!.Initialize();
        _host.Timer.Phase = phase;

        Assert.That(_plugin.Timer.Phase, Is.EqualTo(name));
    }

    // Timer throws before Initialize, like every other member.
    [Test]
    public void Timer_BeforeInitialize_ThrowsWithInitialize()
    {
        Assert.That(() => _plugin!.Timer, Throws.InvalidOperationException.With.Message.Contains("Initialize()"));
    }
}
