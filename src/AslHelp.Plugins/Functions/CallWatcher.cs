using AslHelp.Memory;
using AslHelp.Memory.Watching;

namespace AslHelp.Plugins.Functions;

/// <summary>
///     Represents a watcher of the number of calls of a function.
/// </summary>
internal sealed class CallWatcher : Watcher<long>
{
    private readonly CallCounters _counters;
    private readonly Address _entry;
    private readonly string _text;

    /// <summary>
    ///     Initializes a new instance of the <see cref="CallWatcher"/> class.
    /// </summary>
    /// <param name="ticks">The tick counter that limits the watcher to 1 read per tick.</param>
    /// <param name="counters">The call counters of the game process.</param>
    /// <param name="entry">The address of the 1st instruction of the function.</param>
    /// <param name="text">The text of the function in the log.</param>
    public CallWatcher(ITickCounter ticks, CallCounters counters, Address entry, string text)
        : base(ticks)
    {
        _counters = counters;
        _entry = entry;
        _text = text;
    }

    /// <summary>
    ///     Returns the text of the function in the log.
    /// </summary>
    /// <returns>
    ///     The text, like <c>game.dll+0x1234</c>.
    /// </returns>
    public override string ToString()
    {
        return _text;
    }

    /// <inheritdoc/>
    protected override Result<long> Read()
    {
        return _counters.ReadCount(_entry, _text);
    }
}
