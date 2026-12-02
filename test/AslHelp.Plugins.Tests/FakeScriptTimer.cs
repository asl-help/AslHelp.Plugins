using AslHelp.Plugins.Hosting;
using LiveSplit.Model;
using System.Collections.Generic;

namespace AslHelp.Plugins.Tests;

/// <summary>
///     Provides a timer that records its calls and that a test sets by hand.
/// </summary>
internal sealed class FakeScriptTimer : IScriptTimer
{
    /// <summary>
    ///     Gets the calls the plugin made, in order.
    /// </summary>
    public List<string> Calls { get; } = [];

    /// <summary>
    ///     Gets or sets the phase of the timer. The default is <see cref="TimerPhase.NotRunning"/>.
    /// </summary>
    public TimerPhase Phase { get; set; }

    /// <summary>
    ///     Gets or sets the timing method. The default is real time.
    /// </summary>
    public TimingMethod TimingMethod { get; set; }

    /// <inheritdoc/>
    public void InitializeGameTime()
    {
        Calls.Add(nameof(InitializeGameTime));
    }

    /// <inheritdoc/>
    public void Pause()
    {
        Calls.Add(nameof(Pause));
    }

    /// <inheritdoc/>
    public void Reset()
    {
        Calls.Add(nameof(Reset));
    }

    /// <inheritdoc/>
    public void SkipSplit()
    {
        Calls.Add(nameof(SkipSplit));
    }

    /// <inheritdoc/>
    public void Split()
    {
        Calls.Add(nameof(Split));
    }

    /// <inheritdoc/>
    public void Start()
    {
        Calls.Add(nameof(Start));
    }

    /// <inheritdoc/>
    public void UndoAllPauses()
    {
        Calls.Add(nameof(UndoAllPauses));
    }

    /// <inheritdoc/>
    public void UndoSplit()
    {
        Calls.Add(nameof(UndoSplit));
    }
}
