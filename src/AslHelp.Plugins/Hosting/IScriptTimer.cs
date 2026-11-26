namespace AslHelp.Plugins.Hosting;

/// <summary>
///     Provides the timer of the script runtime.
/// </summary>
internal interface IScriptTimer
{
    /// <summary>
    ///     Gets the phase of the timer, like <c>NotRunning</c> or <c>Running</c>.
    /// </summary>
    string Phase { get; }

    /// <summary>
    ///     Gets or sets the timing method the timer shows.
    /// </summary>
    TimingMethod TimingMethod { get; set; }

    /// <summary>
    ///     Sets up game time for the current run.
    /// </summary>
    void InitializeGameTime();

    /// <summary>
    ///     Pauses a running timer or resumes a paused one.
    /// </summary>
    void Pause();

    /// <summary>
    ///     Resets the timer.
    /// </summary>
    void Reset();

    /// <summary>
    ///     Skips the current split.
    /// </summary>
    void SkipSplit();

    /// <summary>
    ///     Splits.
    /// </summary>
    void Split();

    /// <summary>
    ///     Starts the timer.
    /// </summary>
    void Start();

    /// <summary>
    ///     Removes every pause of the current run.
    /// </summary>
    void UndoAllPauses();

    /// <summary>
    ///     Goes back to the previous split.
    /// </summary>
    void UndoSplit();
}
