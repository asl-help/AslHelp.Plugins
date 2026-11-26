using AslHelp.Engines;
using AslHelp.Memory;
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
///     </para>
///     <para>
///         <c>Count</c> as the last step reads the member <c>Count</c> of an object or else the number of items of a collection.
///     </para>
///     <para>
///         A chain doesn't read on its own. A script assigns it to <c>Watchers["name"]</c> and reads the values of the watcher.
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

        // Keep both readings while the path can't read yet, because both steps succeed then and only a read shows which one fits.
        var count = _path.Count();

        return (member.TryUnwrap(out var memberPath), count.TryUnwrap(out var countPath)) switch
        {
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
}

// Pass an empty memory to the base, because Watcher<T> needs a reader and this watcher only reads the watchers of the path.
file sealed class ChainWatcher : Watcher<object?>
{
    private static readonly BufferMemory _emptyMemory = new(Address.Zero, [], MemoryLayout.X64);

    private Watcher<object?>? _countWatcher;
    private object? _raw;
    private object? _value;
    private Watcher<object?> _watcher;

    public ChainWatcher(ITickCounter ticks, Watcher<object?> watcher, Watcher<object?>? countWatcher)
        : base(ticks, _emptyMemory)
    {
        _watcher = watcher;
        _countWatcher = countWatcher;
    }

    public override string ToString()
    {
        return _watcher.ToString();
    }

    protected override Result<object?> Read(IMemoryReader reader)
    {
        object? raw = _watcher.Current;

        if (_watcher.Error is { } error)
        {
            if (_countWatcher is null)
            {
                return error;
            }

            // Try the count while the member doesn't read and keep the 1st reading that works.
            raw = _countWatcher.Current;

            if (_countWatcher.Error is not null)
            {
                return error;
            }

            _watcher = _countWatcher;
        }

        _countWatcher = null;

        // Convert a changed value only, so an equal value in a new box or a new struct value doesn't allocate on each tick.
        if (!Equals(raw, _raw))
        {
            _raw = raw;
            _value = ScriptValue.From(raw);
        }

        return Result.Ok(_value);
    }
}
