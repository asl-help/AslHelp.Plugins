using AslHelp.Memory;
using AslHelp.Plugins.Functions;
using AslHelp.Plugins.Logging;
using AslHelp.Plugins.Watching;
using LiveSplit.ComponentUtil;

namespace AslHelp.Plugins;

/// <summary>
///     Represents a function of the game process whose calls a script watches.
/// </summary>
public sealed class PluginFunction
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="PluginFunction"/> class.
    /// </summary>
    /// <param name="ticks">The ticks of the plugin.</param>
    /// <param name="counters">The call counters of the game process.</param>
    /// <param name="entry">The address of the 1st instruction of the function.</param>
    /// <param name="text">The text of the function in the log, like <c>game.dll+0x1234</c>.</param>
    /// <param name="log">The log of the plugin.</param>
    internal PluginFunction(TickCounter ticks, CallCounters counters, Address entry, string text, PluginLog log)
    {
        // Keep the value of a failed read, because a count that drops to 0 would look like a call.
        Calls = new(ticks, new CallWatcher(ticks, counters, entry, text), log) { FailAction = MemoryWatcher.ReadFailAction.DontUpdate };
    }

    /// <summary>
    ///     Gets the watcher of the number of calls since the plugin patched the function.
    /// </summary>
    /// <remarks>
    ///     <para>
    ///         The 1st update of the watcher patches the function and isn't a change. Every watcher of the same function reads the
    ///         same count, so a watcher that a script creates later starts at the calls so far. Check <c>Changed</c> for a new call.
    ///     </para>
    ///     <para>
    ///         The patch stays in the game when the script replaces the watcher. <see cref="PluginBase.Exit"/> and
    ///         <see cref="PluginBase.Shutdown"/> put the original code back. A function that 2 scripts patch can stay patched until
    ///         the game exits.
    ///     </para>
    ///     <para>
    ///         A failed read keeps the value, because <c>FailAction</c> starts at <c>DontUpdate</c>. The count of a function that
    ///         can't be patched stays at 0 and the log shows the reason once.
    ///     </para>
    /// </remarks>
    public PluginWatcher<long> Calls { get; }

    /// <summary>
    ///     Returns the text of the function in the log.
    /// </summary>
    /// <returns>
    ///     The module and the offset, like <c>game.dll+0x1234</c>, or the address, like <c>0x7FF6A1B2C3D4</c>.
    /// </returns>
    public override string ToString()
    {
        return Calls.ToString();
    }
}
