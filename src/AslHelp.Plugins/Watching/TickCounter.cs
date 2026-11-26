using AslHelp.Memory.Watching;

namespace AslHelp.Plugins.Watching;

/// <summary>
///     Provides the ticks of a plugin, which move on once per <see cref="PluginBase.Update"/>.
/// </summary>
internal sealed class TickCounter : ITickCounter
{
    /// <inheritdoc/>
    public long Value { get; private set; }

    /// <summary>
    ///     Moves on to the next tick.
    /// </summary>
    public void Advance()
    {
        Value++;
    }
}
