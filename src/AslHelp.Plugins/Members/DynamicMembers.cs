using AslHelp.Plugins.Errors;
using System;
using System.Dynamic;

namespace AslHelp.Plugins.Members;

/// <summary>
///     Provides members and items by name to a script through <see langword="dynamic"/>, like <c>chain.Player.Items[2]</c>.
/// </summary>
/// <remarks>
///     <para>
///         An engine plugin derives from this class for a value whose members a script writes as code,
///         like a member chain or a container of classes. It's the only type of the plugins that uses <see cref="DynamicObject"/>.
///     </para>
///     <para>
///         The binder of C# looks for a real public member first and only calls <see cref="GetMember"/> when there isn't one,
///         so keep the public members of a derived class few.
///         A failure throws an <see cref="InvalidOperationException"/> with the message of the error,
///         so the script stops at the line and LiveSplit shows the reason.
///     </para>
///     <para>
///         A member or an item that's a struct value or an object address reaches the script like the value of a chain,
///         so <see cref="GetMember"/> and <see cref="GetItem"/> can return the values of AslHelp.Engines as they are.
///     </para>
/// </remarks>
public abstract class DynamicMembers : DynamicObject
{
    /// <summary>
    ///     Gets the member that a script reads, like <c>value.Health</c>, through <see cref="GetMember"/>.
    /// </summary>
    /// <param name="binder">The binder of the read.</param>
    /// <param name="result">The member.</param>
    /// <returns>
    ///     <see langword="true"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="binder"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="GetMember"/> fails.
    /// </exception>
    public sealed override bool TryGetMember(GetMemberBinder binder, out object? result)
    {
        ArgumentNullException.ThrowIfNull(binder);

        result = Unwrap(GetMember(binder.Name));

        return true;
    }

    /// <summary>
    ///     Gets the item that a script reads, like <c>value[2]</c> or <c>value["key"]</c>, through <see cref="GetItem"/>.
    /// </summary>
    /// <param name="binder">The binder of the read.</param>
    /// <param name="indexes">The keys between the brackets.</param>
    /// <param name="result">The item.</param>
    /// <returns>
    ///     <see langword="true"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="indexes"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <paramref name="indexes"/> doesn't have 1 key or <see cref="GetItem"/> fails.
    /// </exception>
    public sealed override bool TryGetIndex(GetIndexBinder binder, object?[] indexes, out object? result)
    {
        ArgumentNullException.ThrowIfNull(indexes);

        if (indexes.Length != 1)
        {
            throw new InvalidOperationException(MemberError.IndexCount(ToString(), indexes.Length).Message);
        }

        result = Unwrap(GetItem(indexes[0]));

        return true;
    }

    /// <summary>
    ///     Gets the member called <paramref name="name"/>.
    /// </summary>
    /// <param name="name">The name as the script wrote it.</param>
    /// <returns>
    ///     The member or a failure with the reason for the script author.
    /// </returns>
    protected abstract Result<object?> GetMember(string name);

    /// <summary>
    ///     Gets the item of <paramref name="key"/>.
    /// </summary>
    /// <param name="key">The key as the script wrote it, like an <see cref="int"/> or a <see cref="string"/>.</param>
    /// <returns>
    ///     The item or a failure. The default fails, because the value doesn't have items.
    /// </returns>
    protected virtual Result<object?> GetItem(object? key)
    {
        return MemberError.NotIndexable(ToString());
    }

    private static object? Unwrap(Result<object?> result)
    {
        return result.TryUnwrap(out object? value, out var error) ? ScriptValue.From(value) : throw new InvalidOperationException(error.Message);
    }
}
