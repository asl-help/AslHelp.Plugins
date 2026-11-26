using AslHelp.Plugins.Hosting;
using LiveSplit.Model;

namespace AslHelp.Plugins.Timing;

/// <summary>
///     Controls the LiveSplit timer from a script.
/// </summary>
/// <remarks>
///     The calls do what the buttons of LiveSplit do, without the protection against a double tap.
/// </remarks>
public sealed class PluginTimer
{
    private readonly IScriptHost _scriptHost;

    /// <summary>
    ///     Initializes a new instance of the <see cref="PluginTimer"/> class.
    /// </summary>
    /// <param name="scriptHost">The script runtime whose timer to control.</param>
    internal PluginTimer(IScriptHost scriptHost)
    {
        _scriptHost = scriptHost;
    }

    /// <summary>
    ///     Gets the phase of the timer: <c>NotRunning</c>, <c>Running</c>, <c>Paused</c> or <c>Ended</c>.
    /// </summary>
    public string Phase => _scriptHost.Timer.Phase switch
    {
        TimerPhase.NotRunning => nameof(TimerPhase.NotRunning),
        TimerPhase.Running => nameof(TimerPhase.Running),
        TimerPhase.Paused => nameof(TimerPhase.Paused),
        TimerPhase.Ended => nameof(TimerPhase.Ended),
        var phase => phase.ToString(),
    };

    /// <summary>
    ///     Sets up game time for the current run.
    /// </summary>
    public void InitializeGameTime()
    {
        _scriptHost.Timer.InitializeGameTime();
    }

    /// <summary>
    ///     Pauses a running timer. Does nothing in any other phase.
    /// </summary>
    public void Pause()
    {
        var timer = _scriptHost.Timer;

        // Check the phase, because the pause of LiveSplit resumes a paused timer.
        if (timer.Phase == TimerPhase.Running)
        {
            timer.Pause();
        }
    }

    /// <summary>
    ///     Resets the timer.
    /// </summary>
    public void Reset()
    {
        _scriptHost.Timer.Reset();
    }

    /// <summary>
    ///     Resumes a paused timer. Does nothing in any other phase.
    /// </summary>
    public void Resume()
    {
        var timer = _scriptHost.Timer;

        // Resume through the pause of LiveSplit, because it resumes a paused timer.
        if (timer.Phase == TimerPhase.Paused)
        {
            timer.Pause();
        }
    }

    /// <summary>
    ///     Skips the current split.
    /// </summary>
    public void Skip()
    {
        _scriptHost.Timer.SkipSplit();
    }

    /// <summary>
    ///     Splits.
    /// </summary>
    public void Split()
    {
        _scriptHost.Timer.Split();
    }

    /// <summary>
    ///     Starts the timer.
    /// </summary>
    public void Start()
    {
        _scriptHost.Timer.Start();
    }

    /// <summary>
    ///     Goes back to the previous split.
    /// </summary>
    public void Undo()
    {
        _scriptHost.Timer.UndoSplit();
    }

    /// <summary>
    ///     Removes every pause of the current run.
    /// </summary>
    public void UndoAllPauses()
    {
        _scriptHost.Timer.UndoAllPauses();
    }
}
