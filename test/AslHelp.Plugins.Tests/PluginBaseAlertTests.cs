using AslHelp.Plugins.Hosting;
using NUnit.Framework;

namespace AslHelp.Plugins.Tests;

public sealed class PluginBaseAlertTests
{
    private FakeScriptHost _host = new();
    private FakePlugin? _plugin;

    [SetUp]
    public void SetUp()
    {
        _host = new();
        _plugin = new(_host);
        _plugin.Initialize(new { gameName = "Live" });
    }

    // Yes switches the timer to game time.
    [Test]
    public void AlertGameTime_OnRealTimeAndYes_SwitchesToGameTime()
    {
        _host.ConfirmAnswer = true;

        _plugin!.AlertGameTime();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_host.Prompts, Has.Count.EqualTo(1));
            Assert.That(_host.Timer.TimingMethod, Is.EqualTo(TimingMethod.GameTime));
        }
    }

    // No keeps the timing method.
    [Test]
    public void AlertGameTime_OnRealTimeAndNo_KeepsRealTime()
    {
        _plugin!.AlertGameTime();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_host.Prompts, Has.Count.EqualTo(1));
            Assert.That(_host.Timer.TimingMethod, Is.EqualTo(TimingMethod.RealTime));
        }
    }

    // The question comes once per plugin, also after a no.
    [Test]
    public void AlertGameTime_A2ndTime_SkipsTheQuestion()
    {
        _plugin!.AlertGameTime();
        _plugin.AlertGameTime();

        Assert.That(_host.Prompts, Has.Count.EqualTo(1));
    }

    // A timer on game time skips the question but it still comes once after the user switched back.
    [Test]
    public void AlertGameTime_AlreadyOnGameTime_SkipsTheQuestion()
    {
        _host.Timer.TimingMethod = TimingMethod.GameTime;

        _plugin!.AlertGameTime();
        int before = _host.Prompts.Count;
        _host.Timer.TimingMethod = TimingMethod.RealTime;
        _plugin.AlertGameTime();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(before, Is.Zero);
            Assert.That(_host.Prompts, Has.Count.EqualTo(1));
        }
    }

    // The default text and the caption have the game name and a passed message replaces the text.
    [Test]
    public void AlertLoadless_WithoutAMessage_UsesTheLoadlessTextAndTheGameName()
    {
        FakeScriptHost other = new();
        FakePlugin custom = new(other);
        custom.Initialize(new { gameName = "Live" });

        _plugin!.AlertLoadless();
        custom.AlertLoadless("Use game time.");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_host.Prompts[0].Text, Does.Contain("Live").And.Contain("loads"));
            Assert.That(_host.Prompts[0].Caption, Does.Contain("Live"));
            Assert.That(other.Prompts[0].Text, Is.EqualTo("Use game time."));
        }
    }

    // A switch writes the line timing method: GameTime to the log.
    [Test]
    public void AlertGameTime_OnYes_LogsTheTimingMethod()
    {
        using TraceRecorder trace = new();
        _host.ConfirmAnswer = true;

        _plugin!.AlertGameTime();

        Assert.That(trace.Texts, Is.EqualTo(["[info] [Live] timing method: GameTime"]));
    }

    // Loadless also switches to game time, so after a yes to game time it skips the question.
    [Test]
    public void AlertLoadless_AfterAYesToGameTime_SkipsTheQuestion()
    {
        _host.ConfirmAnswer = true;

        _plugin!.AlertGameTime();
        _plugin.AlertLoadless();

        Assert.That(_host.Prompts, Has.Count.EqualTo(1));
    }

    // Each kind shows its question once on its own, so a no to game time doesn't hide the loadless question.
    [Test]
    public void AlertLoadless_AfterANoToGameTime_ShowsTheQuestionOnce()
    {
        _plugin!.AlertGameTime();
        _plugin.AlertLoadless();
        _plugin.AlertLoadless();

        Assert.That(_host.Prompts, Has.Count.EqualTo(2));
    }

    // The question needs the game name of the options.
    [Test]
    public void Alert_BeforeInitialize_ThrowsWithInitialize()
    {
        FakeScriptHost host = new();
        FakePlugin plugin = new(host);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => plugin.AlertGameTime(), Throws.InvalidOperationException.With.Message.Contains("Initialize()"));
            Assert.That(() => plugin.AlertLoadless(), Throws.InvalidOperationException.With.Message.Contains("Initialize()"));
            Assert.That(() => plugin.AlertRealTime(), Throws.InvalidOperationException.With.Message.Contains("Initialize()"));
            Assert.That(host.Prompts, Is.Empty);
        }
    }

    // Yes switches the timer from game time to real time.
    [Test]
    public void AlertRealTime_OnGameTimeAndYes_SwitchesToRealTime()
    {
        _host.Timer.TimingMethod = TimingMethod.GameTime;
        _host.ConfirmAnswer = true;

        _plugin!.AlertRealTime();

        Assert.That(_host.Timer.TimingMethod, Is.EqualTo(TimingMethod.RealTime));
    }
}
