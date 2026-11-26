using AslHelp.Plugins.Logging;
using AslHelp.Plugins.Members;
using LiveSplit.ComponentUtil;
using System;
using System.Diagnostics;

namespace AslHelp.Plugins.Watching;

/// <summary>
///     Represents a LiveSplit <see cref="MemoryWatcher"/> that gets its value from any watcher of AslHelp.Memory, like the
///     watcher of a chain or of an array.
/// </summary>
/// <remarks>
///     Updates like <see cref="PluginWatcher{T}"/>. <c>Current</c> is <see langword="null"/> before the 1st good read.
///     A struct value or an object address converts like the value of a chain, so a script gets <see cref="StructMembers"/> and
///     <see cref="IntPtr"/>. A value converts again only when it changed, so an unchanged value keeps its object.
/// </remarks>
public sealed class PluginWatcher : MemoryWatcher
{
    private readonly WatcherReader _reader;

    /// <summary>
    ///     Initializes a new instance of the <see cref="PluginWatcher"/> class.
    /// </summary>
    /// <param name="ticks">The ticks of the plugin.</param>
    /// <param name="watcher">The watcher of AslHelp.Memory that reads the value.</param>
    /// <param name="log">The log of the plugin.</param>
    internal PluginWatcher(TickCounter ticks, Memory.Watching.Watcher watcher, PluginLog log)
        : base(IntPtr.Zero)
    {
        _reader = new(ticks, watcher, log);

        // Clear the value of a failed read, so a script doesn't split on the value of an object that is gone.
        FailAction = ReadFailAction.SetZeroOrNull;
    }

    /// <summary>
    ///     Reads the value once and moves <c>Current</c> to <c>Old</c>.
    /// </summary>
    /// <param name="process">The game process, which the watcher doesn't use.</param>
    /// <returns>
    ///     <see langword="true"/> when the value changed.
    /// </returns>
    public override bool Update(Process process)
    {
        if (!_reader.Begin())
        {
            return false;
        }

        Changed = false;
        if (!Enabled || !CheckInterval() || !_reader.Read(this, null))
        {
            return false;
        }

        if (!InitialUpdate)
        {
            InitialUpdate = true;
            return false;
        }

        if (Equals(Current, Old))
        {
            return false;
        }

        Changed = true;

        return true;
    }

    /// <summary>
    ///     Sets both values to <see langword="null"/>, so the next good read fills them and isn't a change.
    /// </summary>
    public override void Reset()
    {
        Current = null;
        Old = null;
        InitialUpdate = false;
        _reader.Reset();
    }

    /// <summary>
    ///     Returns the text of the watcher of AslHelp.Memory.
    /// </summary>
    /// <returns>
    ///     The text, like the path of a chain.
    /// </returns>
    public override string ToString()
    {
        return _reader.Watcher.ToString();
    }
}
