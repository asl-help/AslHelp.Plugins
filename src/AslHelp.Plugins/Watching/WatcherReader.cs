using AslHelp.Memory.Watching;
using AslHelp.Plugins.Logging;
using AslHelp.Plugins.Members;
using LiveSplitWatcher = LiveSplit.ComponentUtil.MemoryWatcher;

namespace AslHelp.Plugins.Watching;

/// <summary>
///     Reads the AslHelp.Memory watcher of a plugin watcher and moves its value into the LiveSplit watcher.
/// </summary>
/// <remarks>
///     The plugin watchers derive from 3 LiveSplit types, so they share this part instead of a base class.
///     The watcher reads with <see cref="FailAction.KeepOld"/>, so its <see cref="Watcher.Changed"/> compares with the last good value and
///     a failed read doesn't throw. The <c>FailAction</c> of LiveSplit decides what a failed read does to the values.
///     An exception of the read still comes back out, like the <c>Win32Exception</c> of a <c>DeepPointer</c> in a LiveSplit watcher.
/// </remarks>
internal sealed class WatcherReader
{
    private readonly WatcherCheck _check = new();
    private readonly PluginLog _log;
    private readonly TickCounter _ticks;

    private bool _filled;

    // Start before the 1st round, so the 1st update reads.
    private long _round = -1;

    /// <summary>
    ///     Initializes a new instance of the <see cref="WatcherReader"/> class.
    /// </summary>
    /// <param name="ticks">The ticks of the plugin, which the watcher reads on.</param>
    /// <param name="watcher">The watcher of AslHelp.Memory.</param>
    /// <param name="log">The log of the plugin, which gets the reason of a failed read.</param>
    public WatcherReader(TickCounter ticks, Watcher watcher, PluginLog log)
    {
        _ticks = ticks;
        _log = log;
        watcher.FailAction = FailAction.KeepOld;
        Watcher = watcher;
    }

    /// <summary>
    ///     Gets the watcher of AslHelp.Memory.
    /// </summary>
    public Watcher Watcher { get; }

    /// <summary>
    ///     Checks whether the update reads.
    /// </summary>
    /// <returns>
    ///     <see langword="false"/> when the latest round of <see cref="PluginBase.Update"/> already updated the watcher.
    /// </returns>
    public bool Begin()
    {
        return _ticks.Begin(ref _round);
    }

    /// <summary>
    ///     Reads the watcher once, logs why the read failed and moves the values of <paramref name="liveSplitWatcher"/> like LiveSplit
    ///     does.
    /// </summary>
    /// <remarks>
    ///     A good read sets <c>Old</c> to <c>Current</c> and takes a new object for <c>Current</c> only when the value changed,
    ///     so an unchanged value keeps its object.
    /// </remarks>
    /// <param name="liveSplitWatcher">The LiveSplit watcher.</param>
    /// <param name="zero">The value of a failed read under <see cref="LiveSplitWatcher.ReadFailAction.SetZeroOrNull"/>.</param>
    /// <returns>
    ///     <see langword="false"/> when the read failed under <see cref="LiveSplitWatcher.ReadFailAction.DontUpdate"/> and the values
    ///     don't change.
    /// </returns>
    public bool Read(LiveSplitWatcher liveSplitWatcher, object? zero)
    {
        object? value = Watcher.Current;
        _check.Check(_log, liveSplitWatcher, Watcher);

        if (Watcher.Error is not null)
        {
            if (liveSplitWatcher.FailAction == LiveSplitWatcher.ReadFailAction.DontUpdate)
            {
                return false;
            }

            _filled = false;
            liveSplitWatcher.Old = liveSplitWatcher.Current;
            liveSplitWatcher.Current = zero;

            return true;
        }

        liveSplitWatcher.Old = liveSplitWatcher.Current;
        if (!_filled || Watcher.Changed)
        {
            _filled = true;
            liveSplitWatcher.Current = ScriptValue.From(value);
        }

        return true;
    }

    /// <summary>
    ///     Takes the value of the next good read, also when it didn't change.
    /// </summary>
    public void Reset()
    {
        _filled = false;
    }
}
