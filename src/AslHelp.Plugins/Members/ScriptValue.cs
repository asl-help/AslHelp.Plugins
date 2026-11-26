using AslHelp.Engines;
using AslHelp.Memory;
using System;
using System.Collections;
using System.Collections.Generic;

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
    ///     a new array, <see cref="HashSet{T}"/> or <see cref="Dictionary{TKey, TValue}"/> of those for one of these types
    ///     and any other value as it is.
    /// </returns>
    public static object? From(object? value)
    {
        return value switch
        {
            StructValue structValue => new StructMembers(structValue),
            Address address => PluginMemory.ToIntPtr(address),
            Address[] addresses => Array.ConvertAll(addresses, PluginMemory.ToIntPtr),
            StructValue[] structValues => Array.ConvertAll(structValues, static structValue => new StructMembers(structValue)),
            IDictionary dictionary when ScriptArguments(dictionary.GetType(), typeof(Dictionary<,>)) is { } arguments
                => FromDictionary(dictionary, arguments),
            IEnumerable set when ScriptArguments(set.GetType(), typeof(HashSet<>)) is { } arguments => FromSet(set, arguments[0]),
            _ => value,
        };
    }

    private static IDictionary FromDictionary(IDictionary dictionary, Type[] arguments)
    {
        var converted = (IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(arguments), dictionary.Count)!;

        foreach (DictionaryEntry entry in dictionary)
        {
            converted.Add(From(entry.Key)!, From(entry.Value));
        }

        return converted;
    }

    // Create the set from a typed array, because HashSet<T> doesn't have an Add of the non-generic interfaces.
    private static object FromSet(IEnumerable set, Type itemType)
    {
        List<object?> converted = [];

        foreach (object? item in set)
        {
            converted.Add(From(item));
        }

        var items = Array.CreateInstance(itemType, converted.Count);

        for (int i = 0; i < converted.Count; i++)
        {
            items.SetValue(converted[i], i);
        }

        // Wrap the array, because an array of a reference type would expand into the params of CreateInstance.
        return Activator.CreateInstance(typeof(HashSet<>).MakeGenericType(itemType), [items])!;
    }

    // Return the type arguments a script reads or null when the type isn't the collection or doesn't need a conversion.
    private static Type[]? ScriptArguments(Type type, Type collectionType)
    {
        if (!type.IsGenericType || type.GetGenericTypeDefinition() != collectionType)
        {
            return null;
        }

        var arguments = type.GetGenericArguments();
        bool converts = false;

        for (int i = 0; i < arguments.Length; i++)
        {
            if (arguments[i] == typeof(Address))
            {
                arguments[i] = typeof(IntPtr);
                converts = true;
            }
            else if (arguments[i] == typeof(StructValue))
            {
                arguments[i] = typeof(StructMembers);
                converts = true;
            }
        }

        return converts ? arguments : null;
    }
}
