using AslHelp.Plugins.Hosting;
using AslHelp.Plugins.Logging;
using LiveSplit.ComponentUtil;
using System;
using System.Diagnostics;

namespace AslHelp.Plugins.Watching;

/// <summary>
///     Represents a LiveSplit <see cref="StringWatcher"/> that gets its string from a watcher of AslHelp.Memory.
/// </summary>
/// <remarks>
///     Updates like <see cref="PluginWatcher{T}"/>. <c>Current</c> is <see langword="null"/> before the 1st good read and keeps
///     its string object while the text doesn't change.
/// </remarks>
public sealed class PluginStringWatcher : StringWatcher
{
    private readonly WatcherReader _reader;

    /// <summary>
    ///     Initializes a new instance of the <see cref="PluginStringWatcher"/> class.
    /// </summary>
    /// <param name="ticks">The ticks of the plugin.</param>
    /// <param name="watcher">The watcher of AslHelp.Memory that reads the string.</param>
    /// <param name="log">The log of the plugin.</param>
    internal PluginStringWatcher(TickCounter ticks, Memory.Watching.Watcher<string> watcher, PluginLog log)
        : base(IntPtr.Zero, ReadStringType.AutoDetect, 0)
    {
        _reader = new(ticks, watcher, log);

        // Clear the value of a failed read, so a script doesn't split on the value of an object that is gone.
        FailAction = ReadFailAction.SetZeroOrNull;
    }

    /// <summary>
    ///     Reads the string once and moves <c>Current</c> to <c>Old</c>.
    /// </summary>
    /// <param name="process">The game process, which the watcher doesn't use.</param>
    /// <returns>
    ///     <see langword="true"/> when the string changed.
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

        OnChangedField.Get(this)?.Invoke(Old, Current);
        Changed = true;

        return true;
    }

    /// <summary>
    ///     Sets both strings to <see langword="null"/>. The next good read fills <c>Current</c> and isn't a change.
    /// </summary>
    public override void Reset()
    {
        base.Reset();
        _reader.Reset();
    }

    /// <summary>
    ///     Returns the text of the watcher of AslHelp.Memory.
    /// </summary>
    /// <returns>
    ///     The text, like the encoding and the start of the string.
    /// </returns>
    public override string ToString()
    {
        return _reader.Watcher.ToString();
    }
}

/// <summary>
///     Provides the getter of the field of the <c>OnChanged</c> event of <see cref="StringWatcher"/>.
/// </summary>
/// <remarks>
///     LiveSplit doesn't have a method that raises the event. A new event wouldn't reach a script that subscribes through
///     <see cref="StringWatcher"/>.
/// </remarks>
file static class OnChangedField
{
    /// <summary>
    ///     Gets the getter, which it creates on the 1st use.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     LiveSplit changed the event.
    /// </exception>
    public static Func<StringWatcher, StringWatcher.StringChangedEventHandler?> Get
        => field ??= PrivateField.Getter<StringWatcher, StringWatcher.StringChangedEventHandler>("OnChanged");
}
