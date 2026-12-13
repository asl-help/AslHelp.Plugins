using AslHelp.Engines;
using AslHelp.Plugins.Errors;
using System;
using System.Collections.Generic;

namespace AslHelp.Plugins.Members;

/// <summary>
///     Provides the members of a struct value to a script by name, like <c>current.pos.X</c>.
/// </summary>
/// <remarks>
///     A member that's a struct or an object address converts like the value of a chain. A name matches ignoring case, but the exact name wins.
///     The instance doesn't change, so <c>old.pos.X</c> keeps the value of the tick before.
///     2 instances are equal when their struct values are, so a watcher only reports a change when a member changes.
/// </remarks>
public sealed class StructMembers : DynamicMembers, IEquatable<StructMembers>
{
    private readonly object?[] _members;
    private readonly StructValue _value;

    /// <summary>
    ///     Initializes a new instance of the <see cref="StructMembers"/> class.
    /// </summary>
    /// <param name="value">The struct value.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="value"/> is <see langword="null"/>.
    /// </exception>
    public StructMembers(StructValue value)
    {
        ArgumentNullException.ThrowIfNull(value);

        _value = value;
        _members = new object?[value.Values.Count];

        for (int i = 0; i < _members.Length; i++)
        {
            _members[i] = ScriptValue.From(value.Values[i]);
        }
    }

    /// <inheritdoc/>
    public bool Equals(StructMembers? other)
    {
        return other is not null && _value.Equals(other._value);
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return Equals(obj as StructMembers);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return _value.GetHashCode();
    }

    /// <summary>
    ///     Returns the type name and each member with its value.
    /// </summary>
    /// <returns>
    ///     The text of the struct value, like <c>Vector(X: 1, Y: 2, Z: 3)</c>.
    /// </returns>
    public override string ToString()
    {
        return _value.ToString();
    }

    /// <inheritdoc/>
    protected override Result<object?> GetMember(string name)
    {
        var names = _value.Names;

        // Look for the exact name first, so a member that only differs by case from another one still reads.
        int index = IndexOf(names, name, StringComparison.Ordinal);
        if (index < 0)
        {
            index = IndexOf(names, name, StringComparison.OrdinalIgnoreCase);
        }

        return index >= 0 ? Result.Ok(_members[index]) : MemberError.NotFound(_value.TypeName, name, string.Join(", ", names));
    }

    private static int IndexOf(IReadOnlyList<string> names, string name, StringComparison comparison)
    {
        for (int i = 0; i < names.Count; i++)
        {
            if (string.Equals(names[i], name, comparison))
            {
                return i;
            }
        }

        return -1;
    }
}
