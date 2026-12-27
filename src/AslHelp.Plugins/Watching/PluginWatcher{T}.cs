using AslHelp.Plugins.Hosting;
using AslHelp.Plugins.Logging;
using LiveSplit.ComponentUtil;
using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace AslHelp.Plugins.Watching;

/// <summary>
///     Represents a LiveSplit <see cref="MemoryWatcher{T}"/> that gets its value from a watcher of AslHelp.Memory.
/// </summary>
/// <remarks>
///     <para>
///         A script uses it like any LiveSplit watcher, also in a <see cref="MemoryWatcherList"/> of its own.
///         Each <see cref="Update"/> reads once, so <c>UpdateAll(game)</c> of a list of the script doesn't need
///         <see cref="PluginBase.Update"/>. A watcher that the round of <see cref="PluginBase.Update"/> already updated ignores
///         the next update outside the round, so <see cref="MemoryWatcher.Changed"/> keeps its value.
///     </para>
///     <para>
///         <see cref="Update"/> doesn't use its process, because the plugin reads the game it opened.
///         A failed read logs its reason once, like <c>watcher hp: reason</c>. The read sets the value to 0, because
///         <c>FailAction</c> starts at <c>SetZeroOrNull</c> and not at the <c>DontUpdate</c> of LiveSplit.
///         Only <see cref="PluginFunction.Calls"/> starts at <c>DontUpdate</c>, so a failed read keeps the count.
///     </para>
/// </remarks>
/// <typeparam name="T">The type of the value.</typeparam>
public sealed class PluginWatcher<T> : MemoryWatcher<T>
    where T : unmanaged
{
    // Box the 0 once, so SetZeroOrNull doesn't allocate on each failed read.
    private static readonly object _zero = default(T);

    private readonly WatcherReader _reader;

    /// <summary>
    ///     Initializes a new instance of the <see cref="PluginWatcher{T}"/> class.
    /// </summary>
    /// <param name="ticks">The ticks of the plugin.</param>
    /// <param name="watcher">The watcher of AslHelp.Memory that reads the value.</param>
    /// <param name="log">The log of the plugin.</param>
    internal PluginWatcher(TickCounter ticks, Memory.Watching.Watcher<T> watcher, PluginLog log)
        : base(IntPtr.Zero)
    {
        _reader = new(ticks, watcher, log);

        // Clear the value of a failed read, so a script doesn't split on the value of an object that is gone.
        FailAction = ReadFailAction.SetZeroOrNull;

        // Start at 0 like the typed Current, so MapTo writes 0 and not null before the 1st read that works.
        Current = default;
        Old = default;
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
        if (!Enabled || !CheckInterval() || !_reader.Read(this, _zero))
        {
            return false;
        }

        if (!InitialUpdate)
        {
            InitialUpdate = true;
            return false;
        }

        // Compare the typed values, because base.Current is the T of MemoryWatcher<T> and object.Equals would box both on each update.
        if (EqualityComparer<T>.Default.Equals(Current, Old))
        {
            return false;
        }

        OnChangedField<T>.Get(this)?.Invoke(Old, Current);
        Changed = true;

        return true;
    }

    /// <summary>
    ///     Sets both values to 0. The next good read fills <c>Current</c> and isn't a change.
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
    ///     The text, like the path of a chain.
    /// </returns>
    public override string ToString()
    {
        return _reader.Watcher.ToString();
    }
}

/// <summary>
///     Provides the getter of the field of the <c>OnChanged</c> event of <see cref="MemoryWatcher{T}"/>.
/// </summary>
/// <remarks>
///     LiveSplit doesn't have a method that raises the event. A new event wouldn't reach a script that subscribes through
///     <see cref="MemoryWatcher{T}"/>.
/// </remarks>
/// <typeparam name="T">The type of the value.</typeparam>
file static class OnChangedField<T>
    where T : struct
{
    /// <summary>
    ///     Gets the getter, which it creates on the 1st use.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     LiveSplit changed the event.
    /// </exception>
    public static Func<MemoryWatcher<T>, MemoryWatcher<T>.DataChangedEventHandler?> Get
        => field ??= PrivateField.Getter<MemoryWatcher<T>, MemoryWatcher<T>.DataChangedEventHandler>("OnChanged");
}
