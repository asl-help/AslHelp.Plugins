namespace AslHelp.Plugins.Hosting;

/// <summary>
///     Specifies the time a timer shows.
/// </summary>
/// <remarks>
///     Matches the <c>TimingMethod</c> enum of LiveSplit member for member.
/// </remarks>
internal enum TimingMethod
{
    /// <summary>
    ///     The time since the start of the run.
    /// </summary>
    RealTime,

    /// <summary>
    ///     The time the script reports, like the time without loads.
    /// </summary>
    GameTime,
}
