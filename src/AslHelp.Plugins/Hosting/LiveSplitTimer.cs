using LiveSplit.Model;

namespace AslHelp.Plugins.Hosting;

/// <summary>
///     Provides the timer of LiveSplit through a <see cref="TimerModel"/> over the state of the timer window.
/// </summary>
/// <param name="state">The state of the timer window.</param>
internal sealed class LiveSplitTimer(
    LiveSplitState state) : IScriptTimer
{
    private readonly TimerModel _model = new() { CurrentState = state };

    /// <inheritdoc/>
    public TimerPhase Phase => state.CurrentPhase;

    /// <inheritdoc/>
    public TimingMethod TimingMethod
    {
        get => state.CurrentTimingMethod;
        set => state.CurrentTimingMethod = value;
    }

    /// <inheritdoc/>
    public void InitializeGameTime()
    {
        _model.InitializeGameTime();
    }

    /// <inheritdoc/>
    public void Pause()
    {
        _model.Pause();
    }

    /// <inheritdoc/>
    public void Reset()
    {
        _model.Reset();
    }

    /// <inheritdoc/>
    public void SkipSplit()
    {
        _model.SkipSplit();
    }

    /// <inheritdoc/>
    public void Split()
    {
        _model.Split();
    }

    /// <inheritdoc/>
    public void Start()
    {
        _model.Start();
    }

    /// <inheritdoc/>
    public void UndoAllPauses()
    {
        _model.UndoAllPauses();
    }

    /// <inheritdoc/>
    public void UndoSplit()
    {
        _model.UndoSplit();
    }
}
