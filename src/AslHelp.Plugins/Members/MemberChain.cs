using AslHelp.Engines;
using AslHelp.Memory.Watching;
using AslHelp.Plugins.Errors;
using System;

namespace AslHelp.Plugins.Members;

/// <summary>
///     Represents a path of an engine that a script writes as code (<c>root.Player.Items[2]</c>) and registers as a watcher.
/// </summary>
/// <remarks>
///     <para>
///         Each member and each item is a step of <see cref="IMemberPath"/> and returns a new chain. A step doesn't read the game,
///         so a step that doesn't fit the game, like a misspelled member, fails the 1st read that reaches it.
///         Its watcher reports each failed read and the plugin logs a step that doesn't fit as an error.
///     </para>
///     <para>
///         A member called <c>Count</c> after an array, a set or a map reads the number of its items, by the rule of the engine.
///     </para>
///     <para>
///         A chain doesn't read on its own. A script assigns it to <c>Watchers["name"]</c>, passes it to <c>Watch</c> or reads it once
///         with <c>Read</c> of the plugin.
///         The watcher returns a struct as its members by name and an object as an <see cref="IntPtr"/>.
///         The chain implements <see cref="IWatcherSource"/> explicitly and doesn't have any other public member than
///         <see cref="ToString"/>, so a member of the game with any other name is a step.
///     </para>
/// </remarks>
public sealed class MemberChain : DynamicMembers, IWatcherSource
{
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
        return _path.Read();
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
        return _path.Read<T>();
    }

    /// <inheritdoc/>
    Watcher IWatcherSource.CreateWatcher(ITickCounter ticks)
    {
        return _path.CreateWatcher(ticks);
    }

    /// <inheritdoc/>
    protected override Result<object?> GetMember(string name)
    {
        return Result.Ok<object?>(new MemberChain(_path.Member(name)));
    }

    /// <inheritdoc/>
    protected override Result<object?> GetItem(object? key)
    {
        if (!PathKey.TryCreate(key, out var pathKey))
        {
            return MemberError.KeyInvalid(ToString(), key?.GetType().Name ?? "null");
        }

        return Result.Ok<object?>(new MemberChain(_path.Item(pathKey)));
    }
}
