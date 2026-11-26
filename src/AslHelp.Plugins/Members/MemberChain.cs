using AslHelp.Engines;
using AslHelp.Engines.Errors;
using AslHelp.Memory.Watching;
using AslHelp.Plugins.Errors;
using System;

namespace AslHelp.Plugins.Members;

/// <summary>
///     Represents a path of an engine that a script writes as code (<c>root.Player.Items[2]</c>) and registers as a watcher.
/// </summary>
/// <remarks>
///     <para>
///         Each member and each item is a step of <see cref="IMemberPath"/> and returns a new chain.
///         A step that doesn't fit the game throws an <see cref="InvalidOperationException"/> with the text of the path,
///         like a misspelled member. A path that doesn't read yet, like on a null object, still works and its watcher reports each failed read.
///         A step the engine couldn't check then fails on the 1st read that reaches it and the plugin logs it as an error.
///     </para>
///     <para>
///         <c>Count</c> as the last step reads the member <c>Count</c> of an object or else the number of items of a collection.
///         When the engine couldn't check either of them, the 1st read that shows the member doesn't fit switches to the number of items.
///     </para>
///     <para>
///         A chain doesn't read on its own. A script assigns it to <c>Watchers["name"]</c>, passes it to <c>Watch</c> or reads it once
///         with <c>Read</c> of the plugin.
///         The watcher gives a struct as its members by name and an object as an <see cref="IntPtr"/>.
///         The chain implements <see cref="IWatcherSource{T}"/> explicitly and doesn't have any other public member than
///         <see cref="ToString"/>, so a member of the game with any other name is a step.
///     </para>
/// </remarks>
public sealed class MemberChain : DynamicMembers, IWatcherSource<object?>
{
    private const string CountName = "Count";

    private readonly IMemberPath? _countPath;
    private readonly IMemberPath _path;

    /// <summary>
    ///     Initializes a new instance of the <see cref="MemberChain"/> class.
    /// </summary>
    /// <param name="path">The path the chain starts with, like the path of a root of the engine.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="path"/> is <see langword="null"/>.
    /// </exception>
    public MemberChain(IMemberPath path)
    {
        ArgumentNullException.ThrowIfNull(path);

        _path = path;
    }

    private MemberChain(IMemberPath path, IMemberPath countPath)
    {
        _path = path;
        _countPath = countPath;
    }

    /// <summary>
    ///     Returns the path as it's written.
    /// </summary>
    /// <returns>
    ///     The text of the path, like <c>World.Player.Items[2]</c>.
    /// </returns>
    public override string ToString()
    {
        return _path.ToString();
    }

    /// <summary>
    ///     Reads the value at the end of the chain once.
    /// </summary>
    /// <returns>
    ///     The value in the type the engine reads it as or a failure with the reason.
    /// </returns>
    internal Result<object?> Read()
    {
        var result = _path.Read();

        return _countPath is not null && IsShapeMismatch(result) ? CountOrMember(_countPath.Read(), result) : result;
    }

    /// <summary>
    ///     Reads the value of type <typeparamref name="T"/> at the end of the chain once.
    /// </summary>
    /// <typeparam name="T">The type of the value.</typeparam>
    /// <returns>
    ///     The value or a failure with the reason, also when the engine doesn't read the value as <typeparamref name="T"/>.
    /// </returns>
    internal Result<T> Read<T>()
    {
        var result = _path.Read<T>();

        return _countPath is not null && IsShapeMismatch(result) ? CountOrMember(_countPath.Read<T>(), result) : result;
    }

    /// <inheritdoc/>
    Watcher<object?> IWatcherSource<object?>.CreateWatcher(ITickCounter ticks)
    {
        ArgumentNullException.ThrowIfNull(ticks);

        return new ChainWatcher(ticks, _path.CreateWatcher(ticks), _countPath?.CreateWatcher(ticks));
    }

    /// <inheritdoc/>
    Watcher IWatcherSource.CreateWatcher(ITickCounter ticks)
    {
        return ((IWatcherSource<object?>)this).CreateWatcher(ticks);
    }

    /// <inheritdoc/>
    protected override Result<object?> GetMember(string name)
    {
        var member = _path.Member(name);

        if (name != CountName)
        {
            return member.Map(static path => (object?)new MemberChain(path));
        }

        // Keep both readings when the engine checked neither step, because only a read shows which one fits then.
        var count = _path.Count();

        return (member.TryUnwrap(out var memberPath), count.TryUnwrap(out var countPath)) switch
        {
            (true, true) when memberPath!.IsChecked => new MemberChain(memberPath),
            (true, true) when countPath!.IsChecked => new MemberChain(countPath),
            (true, true) => new MemberChain(memberPath!, countPath!),
            (true, false) => new MemberChain(memberPath!),
            (false, true) => new MemberChain(countPath!),
            (false, false) => member.UnwrapErr(),
        };
    }

    /// <inheritdoc/>
    protected override Result<object?> GetItem(object? key)
    {
        if (!PathKey.TryCreate(key, out var pathKey))
        {
            return MemberError.KeyInvalid(ToString(), key?.GetType().Name ?? "null");
        }

        return _path.Item(pathKey).Map(static path => (object?)new MemberChain(path));
    }

    // Keep the error of the member only when the number of items doesn't fit either, like the watcher of the chain does.
    private static Result<T> CountOrMember<T>(Result<T> count, Result<T> member)
    {
        return IsShapeMismatch(count) ? member : count;
    }

    private static bool IsShapeMismatch<T>(Result<T> result)
    {
        return result.TryUnwrapErr(out var error) && error is MemberPathError { IsShapeMismatch: true };
    }
}

// Read the member and switch to the number of items for good once the member doesn't fit the class of the object.
file sealed class ChainWatcher : Watcher<object?>
{
    private Watcher<object?>? _countWatcher;
    private Watcher<object?> _watcher;

    public ChainWatcher(ITickCounter ticks, Watcher<object?> watcher, Watcher<object?>? countWatcher)
        : base(ticks)
    {
        _watcher = watcher;
        _countWatcher = countWatcher;
    }

    public override string ToString()
    {
        return _watcher.ToString();
    }

    protected override Result<object?> Read()
    {
        object? value = _watcher.Current;

        if (_watcher.Error is { } error)
        {
            if (_countWatcher is null || error is not MemberPathError { IsShapeMismatch: true })
            {
                return error;
            }

            value = _countWatcher.Current;
            if (_countWatcher.Error is { } countError)
            {
                // Give the reason of the number of items when it fits but doesn't read yet, so a valid Count doesn't log a typo.
                return countError is MemberPathError { IsShapeMismatch: true } ? error : countError;
            }

            _watcher = _countWatcher;
        }

        _countWatcher = null;

        return Result.Ok(value);
    }
}
