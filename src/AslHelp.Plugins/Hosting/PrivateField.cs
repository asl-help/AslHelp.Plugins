using System;
using System.Linq.Expressions;
using System.Reflection;

namespace AslHelp.Plugins.Hosting;

/// <summary>
///     Creates typed delegates over a private instance field.
///     The host uses them for the fields of LiveSplit that don't have a public accessor.
/// </summary>
/// <remarks>
///     Each delegate is a compiled expression, so a read or a write costs a field access.
/// </remarks>
internal static class PrivateField
{
    /// <summary>
    ///     Creates a getter of a private instance field.
    /// </summary>
    /// <typeparam name="TOwner">The type that declares the field.</typeparam>
    /// <typeparam name="TField">The type of the field.</typeparam>
    /// <param name="fieldName">The name of the field.</param>
    /// <returns>
    ///     The getter.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="TOwner"/> doesn't have a private instance field <paramref name="fieldName"/> of type
    ///     <typeparamref name="TField"/>.
    /// </exception>
    public static Func<TOwner, TField?> Getter<TOwner, TField>(string fieldName)
        where TField : class
    {
        var owner = Expression.Parameter(typeof(TOwner), "owner");
        var read = Expression.Field(owner, Find<TOwner, TField>(fieldName));

        return Expression.Lambda<Func<TOwner, TField?>>(read, owner).Compile();
    }

    /// <summary>
    ///     Creates a setter of a private instance field.
    /// </summary>
    /// <typeparam name="TOwner">The type that declares the field.</typeparam>
    /// <typeparam name="TField">The type of the field.</typeparam>
    /// <param name="fieldName">The name of the field.</param>
    /// <returns>
    ///     The setter.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     <typeparamref name="TOwner"/> doesn't have a private instance field <paramref name="fieldName"/> of type
    ///     <typeparamref name="TField"/> or the field is readonly.
    /// </exception>
    public static Action<TOwner, TField?> Setter<TOwner, TField>(string fieldName)
        where TField : class
    {
        var field = Find<TOwner, TField>(fieldName);
        if (field.IsInitOnly)
        {
            throw new InvalidOperationException(SR.FormatHostFieldReadOnly(typeof(TOwner).Name, fieldName));
        }

        var owner = Expression.Parameter(typeof(TOwner), "owner");
        var value = Expression.Parameter(typeof(TField), "value");
        var write = Expression.Assign(Expression.Field(owner, field), value);

        return Expression.Lambda<Action<TOwner, TField?>>(write, owner, value).Compile();
    }

    // Check the type of the field here, so a changed type throws with the field and the type in the message.
    private static FieldInfo Find<TOwner, TField>(string fieldName)
    {
        var field = typeof(TOwner).GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);

        return field is not null && field.FieldType == typeof(TField)
            ? field
            : throw new InvalidOperationException(SR.FormatHostFieldNotFound(typeof(TOwner).Name, fieldName, typeof(TField).Name));
    }
}
