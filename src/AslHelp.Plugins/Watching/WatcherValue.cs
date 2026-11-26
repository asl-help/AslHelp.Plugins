using AslHelp.Memory.Watching;
using AslHelp.Plugins.Members;
using System;
using System.Collections.Generic;

namespace AslHelp.Plugins.Watching;

/// <summary>
///     Provides the current value of a watcher as an object, without <see langword="dynamic"/>.
/// </summary>
internal abstract class WatcherValue
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="WatcherValue"/> class.
    /// </summary>
    /// <param name="watcher">The watcher.</param>
    private protected WatcherValue(Watcher watcher)
    {
        Watcher = watcher;
    }

    /// <summary>
    ///     Gets the watcher.
    /// </summary>
    public Watcher Watcher { get; }

    /// <summary>
    ///     Gets the current value of the watcher as a script reads it. An equal value returns the same object as the last call.
    /// </summary>
    /// <remarks>
    ///     A struct value or an object address of any watcher source converts like the value of a chain.
    /// </remarks>
    public abstract object? Current { get; }

    /// <summary>
    ///     Creates the value of <paramref name="watcher"/>.
    /// </summary>
    /// <param name="watcher">The watcher, which derives from <see cref="Watcher{T}"/>.</param>
    /// <returns>
    ///     The value.
    /// </returns>
    public static WatcherValue Create(Watcher watcher)
    {
        // Go up to Watcher<T>, which every watcher derives from because the constructor of Watcher is private protected.
        var type = watcher.GetType();
        while (!type.IsGenericType || type.GetGenericTypeDefinition() != typeof(Watcher<>))
        {
            type = type.BaseType!;
        }

        var valueType = typeof(WatcherValue<>).MakeGenericType(type.GetGenericArguments());

        return (WatcherValue)Activator.CreateInstance(valueType, watcher)!;
    }
}

file sealed class WatcherValue<T>(Watcher<T> watcher) : WatcherValue(watcher)
{
    private object? _box;
    private bool _boxed;
    private T? _value;

    public override object? Current
    {
        get
        {
            var value = watcher.Current;
            if (!_boxed || !EqualityComparer<T?>.Default.Equals(value, _value))
            {
                _box = ScriptValue.From(value);
                _boxed = true;
                _value = value;
            }

            return _box;
        }
    }
}
