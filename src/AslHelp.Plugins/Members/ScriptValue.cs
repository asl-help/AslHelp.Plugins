using AslHelp.Engines;
using AslHelp.Memory;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace AslHelp.Plugins.Members;

/// <summary>
///     Converts the value of an engine path to the value a script reads.
/// </summary>
/// <remarks>
///     A script can't refer to a type of AslHelp.Engines or AslHelp.Memory, so a struct value gets its members by name
///     and an object address becomes an <see cref="IntPtr"/>. The same goes for the items of an array, a set or a map.
/// </remarks>
internal static class ScriptValue
{
    /// <summary>
    ///     Converts <paramref name="value"/>.
    /// </summary>
    /// <param name="value">The value of the path.</param>
    /// <returns>
    ///     A <see cref="StructMembers"/> for a <see cref="StructValue"/>, an <see cref="IntPtr"/> for an <see cref="Address"/>,
    ///     a new array or <see cref="HashSet{T}"/> of those for an array or a set of these types,
    ///     a new <see cref="Dictionary{TKey, TValue}"/> of <see cref="object"/> keys and values for a map with these types as its keys
    ///     or its values and any other value as it is.
    /// </returns>
    public static object? From(object? value)
    {
        return value switch
        {
            StructValue structValue => ToMembers(structValue),
            Address address => ToIntPtr(address),
            Address[] addresses => Array.ConvertAll(addresses, ToIntPtr),
            StructValue[] structValues => Array.ConvertAll(structValues, ToMembers),
            HashSet<Address> addresses => new HashSet<IntPtr>(addresses.Select(ToIntPtr)),
            HashSet<StructValue> structValues => new HashSet<StructMembers>(structValues.Select(ToMembers)),
            IDictionary map when NeedsConversion(map.Keys) || NeedsConversion(map.Values) => FromMap(map),
            _ => value,
        };
    }

    // Check the type of the keys or the values and not the items, so an empty map of objects also gets types a script can use.
    private static bool NeedsConversion(ICollection items)
    {
        return items is IEnumerable<Address> or IEnumerable<StructValue>;
    }

    private static Dictionary<object, object?> FromMap(IDictionary map)
    {
        Dictionary<object, object?> converted = [with(map.Count)];

        foreach (DictionaryEntry entry in map)
        {
            converted.Add(From(entry.Key)!, From(entry.Value));
        }

        return converted;
    }

    private static IntPtr ToIntPtr(Address address)
    {
        return (IntPtr)address;
    }

    private static StructMembers ToMembers(StructValue structValue)
    {
        return new(structValue);
    }
}
