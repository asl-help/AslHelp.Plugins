using AslHelp.Memory.Watching;

namespace AslHelp.Plugins.Watching;

/// <summary>
///     Provides the ticks of a plugin and the round of <see cref="PluginBase.Update"/>, which updates the watchers of
///     <see cref="PluginBase.Watchers"/> in 1 tick.
/// </summary>
/// <remarks>
///     A watcher updated outside the round moves on to a tick of its own, so each update of a script list is 1 fresh read.
/// </remarks>
internal sealed class TickCounter : ITickCounter
{
    private bool _inRound;
    private long _round;

    /// <inheritdoc/>
    public long Value { get; private set; }

    /// <summary>
    ///     Starts the next round on a new tick.
    /// </summary>
    public void BeginRound()
    {
        Value++;
        _round++;
        _inRound = true;
    }

    /// <summary>
    ///     Ends the round.
    /// </summary>
    public void EndRound()
    {
        _inRound = false;
    }

    /// <summary>
    ///     Checks whether a watcher reads on this update and moves on to a new tick for an update outside the round.
    /// </summary>
    /// <param name="round">The round of the watcher's last update. It starts at -1 and the call sets it.</param>
    /// <returns>
    ///     <see langword="false"/> when the latest round already updated the watcher, inside the round or on the 1st update after it.
    /// </returns>
    public bool Begin(ref long round)
    {
        if (round == _round)
        {
            // Skip only the 1st update after the round, so a script that stops calling PluginBase.Update() still gets new values.
            if (!_inRound)
            {
                round = -1;
            }

            return false;
        }

        if (_inRound)
        {
            round = _round;
        }
        else
        {
            Value++;
        }

        return true;
    }
}
