using AslHelp.Engines.Unreal;
using AslHelp.Plugins.Members;
using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

namespace AslHelp.Plugins.Unreal;

/// <summary>
///     Provides a loaded class of the game to a script with its properties, its live objects and its derived classes.
/// </summary>
public sealed class UnrealClassSurface
{
    private const string GetJustification = "A lookup that reads the game is a Get method in every engine plugin, like GetProperty.";

    private readonly UnrealClass _class;

    /// <summary>
    ///     Initializes a new instance of the <see cref="UnrealClassSurface"/> class.
    /// </summary>
    /// <param name="klass">The class.</param>
    internal UnrealClassSurface(UnrealClass klass)
    {
        _class = klass;
    }

    /// <summary>
    ///     Gets the address of the class.
    /// </summary>
    public IntPtr Address => (IntPtr)_class.Address;

    /// <summary>
    ///     Gets the name of the class, like <c>Actor</c>.
    /// </summary>
    public string Name => _class.Name;

    /// <summary>
    ///     Lists the loaded classes that derive from this class, directly or over other classes.
    /// </summary>
    /// <returns>
    ///     The classes in the order of the object array, without this class.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     The object array doesn't read.
    /// </exception>
    [SuppressMessage("Design", "CA1024:Use properties where appropriate", Justification = GetJustification)]
    public UnrealClassSurface[] GetDerivedClasses()
    {
        return [.. _class.GetDerivedClasses().Unwrap().Select(static klass => new UnrealClassSurface(klass))];
    }

    /// <summary>
    ///     Lists the live objects of exactly this class, each as the start of a chain, like <c>GetInstances()[0].Hp</c>.
    /// </summary>
    /// <remarks>
    ///     Leaves out objects of derived classes and the class default object. A chain of an object fails each read once the game frees it.
    /// </remarks>
    /// <returns>
    ///     A chain per object in the order of the object array, empty for a class without objects.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     The object array doesn't read.
    /// </exception>
    [SuppressMessage("Design", "CA1024:Use properties where appropriate", Justification = GetJustification)]
    public MemberChain[] GetInstances()
    {
        return [.. _class.GetInstances().Unwrap().Select(static obj => new MemberChain(obj.Path))];
    }

    /// <summary>
    ///     Lists the properties that this class declares itself, without the properties of its super classes.
    /// </summary>
    /// <returns>
    ///     The properties in declaration order.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     The properties don't read.
    /// </exception>
    [SuppressMessage("Design", "CA1024:Use properties where appropriate", Justification = GetJustification)]
    public UnrealPropertySurface[] GetProperties()
    {
        return [.. _class.Properties.Unwrap().Select(static property => new UnrealPropertySurface(property))];
    }

    /// <summary>
    ///     Finds the property called <paramref name="name"/> on this class or a class up its super chain.
    /// </summary>
    /// <remarks>
    ///     Ignores case like the engine, but a property with the exact name wins.
    /// </remarks>
    /// <param name="name">The name of the property.</param>
    /// <returns>
    ///     The property.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="name"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     No class on the chain declares it or the properties don't read.
    /// </exception>
    public UnrealPropertySurface GetProperty(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        return new UnrealPropertySurface(_class.FindProperty(name).Unwrap());
    }

    /// <summary>
    ///     Returns the name of the class.
    /// </summary>
    /// <returns>
    ///     The name.
    /// </returns>
    public override string ToString()
    {
        return _class.ToString();
    }
}
