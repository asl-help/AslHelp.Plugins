using AslHelp.Plugins.Logging;
using LiveSplit.ComponentUtil;
using System;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace AslHelp.Plugins.Watching;

/// <summary>
///     Represents a LiveSplit <see cref="MemoryWatcher"/> that gets its array from a watcher of AslHelp.Memory.
/// </summary>
/// <remarks>
///     Updates like <see cref="PluginWatcher{T}"/>.
/// </remarks>
/// <typeparam name="T">The type of a value, like <see langword="int"/> or <see langword="float"/>.</typeparam>
[SuppressMessage(
    "Performance",
    "CA1819:Properties should not return arrays",
    Justification = "Current and Old are the names of LiveSplit and a copy on each get would allocate.")]
public sealed class PluginArrayWatcher<T> : MemoryWatcher
    where T : unmanaged
{
    private readonly WatcherReader _reader;

    /// <summary>
    ///     Initializes a new instance of the <see cref="PluginArrayWatcher{T}"/> class.
    /// </summary>
    /// <param name="ticks">The ticks of the plugin.</param>
    /// <param name="watcher">The watcher of AslHelp.Memory that reads the array.</param>
    /// <param name="log">The log of the plugin.</param>
    internal PluginArrayWatcher(TickCounter ticks, Memory.Watching.Watcher<T[]> watcher, PluginLog log)
        : base(IntPtr.Zero)
    {
        _reader = new(ticks, watcher, log);

        // Clear the array of a failed read, so a script doesn't split on the values of an object that is gone.
        FailAction = ReadFailAction.SetZeroOrNull;
    }

    /// <summary>
    ///     Gets or sets the array from the latest read.
    /// </summary>
    /// <remarks>
    ///     <see langword="null"/> before the 1st good read. A failed read sets <c>Current</c> to <see langword="null"/> again, unless
    ///     <c>FailAction</c> is <c>DontUpdate</c>. The array keeps its object while the values don't change.
    /// </remarks>
    public new T[]? Current
    {
        get => (T[]?)base.Current;
        set => base.Current = value;
    }

    /// <summary>
    ///     Gets or sets the array from the read before the latest read.
    /// </summary>
    public new T[]? Old
    {
        get => (T[]?)base.Old;
        set => base.Old = value;
    }

    /// <summary>
    ///     Reads the array once and moves <c>Current</c> to <c>Old</c>.
    /// </summary>
    /// <param name="process">The game process, which the watcher doesn't use.</param>
    /// <returns>
    ///     <see langword="true"/> when the array changed.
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

        // Compare the objects and not the values, because the reader only takes a new array when a value changed.
        // Read both arrays through the base type, because a script can set an object of another type through MemoryWatcher and the
        // cast in Current would throw.
        if (ReferenceEquals(base.Current, base.Old))
        {
            return false;
        }

        Changed = true;

        return true;
    }

    /// <summary>
    ///     Sets both arrays to <see langword="null"/>. The next good read fills <c>Current</c> and isn't a change.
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
    ///     The text, like <c>Int32[4] at 0x1000 0x10</c>.
    /// </returns>
    public override string ToString()
    {
        return _reader.Watcher.ToString();
    }
}
