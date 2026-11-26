using AslHelp.Plugins.Timing;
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
    [TestCase("Running", 1)]
    [TestCase("Paused", 0)]
    [TestCase("NotRunning", 0)]
    public void TimerPause_InAPhase_PausesOnlyARunningTimer(string phase, int calls)
    {
        _plugin!.Initialize();
        _host.Timer.Phase = phase;

        _plugin.Timer.Pause();

        Assert.That(_host.Timer.Calls, Has.Count.EqualTo(calls));
    }

    // Resume also uses the toggle, so only a paused timer gets the call.
    [TestCase("Running", 0)]
    [TestCase("Paused", 1)]
    [TestCase("Ended", 0)]
    public void TimerResume_InAPhase_ResumesOnlyAPausedTimer(string phase, int calls)
    {
        _plugin!.Initialize();
        _host.Timer.Phase = phase;

        _plugin.Timer.Resume();

        Assert.That(_host.Timer.Calls, Has.Count.EqualTo(calls));
    }

    // The phase is the name of the phase of LiveSplit.
    [TestCase("NotRunning")]
    [TestCase("Running")]
    [TestCase("Paused")]
    [TestCase("Ended")]
    public void TimerPhase_ReadsTheHost(string phase)
    {
        _plugin!.Initialize();
        _host.Timer.Phase = phase;

        Assert.That(_plugin.Timer.Phase, Is.EqualTo(phase));
    }

    // Timer throws before Initialize, like every other member.
    [Test]
    public void Timer_BeforeInitialize_ThrowsWithInitialize()
    {
        Assert.That(() => _plugin!.Timer, Throws.InvalidOperationException.With.Message.Contains("Initialize()"));
    }
}
