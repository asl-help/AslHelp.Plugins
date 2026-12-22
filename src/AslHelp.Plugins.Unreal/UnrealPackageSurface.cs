using AslHelp.Engines.Unreal;
using AslHelp.Plugins.Members;
using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

namespace AslHelp.Plugins.Unreal;

/// <summary>
///     Provides a loaded package of the game and its classes to a script.
/// </summary>
/// <remarks>
///     A script writes a class as a member (<c>package.FixtureItem</c>) or calls <see cref="GetClass"/>.
///     The members of this type win over a class with the same name, so use <see cref="GetClass"/> for a class called <c>Name</c>.
/// </remarks>
public sealed class UnrealPackageSurface : DynamicMembers
{
    private readonly UnrealPackage _package;

    /// <summary>
    ///     Initializes a new instance of the <see cref="UnrealPackageSurface"/> class.
    /// </summary>
    /// <param name="package">The package.</param>
    internal UnrealPackageSurface(UnrealPackage package)
    {
        _package = package;
    }

    /// <summary>
    ///     Gets the address of the package.
    /// </summary>
    public IntPtr Address => (IntPtr)_package.Address;

    /// <summary>
    ///     Gets the name of the package, like <c>/Script/Engine</c>.
    /// </summary>
    public string Name => _package.Name;

    /// <summary>
    ///     Finds the loaded class of the package called <paramref name="name"/>.
    /// </summary>
    /// <remarks>
    ///     Ignores case like the engine, but a class with the exact name wins.
    /// </remarks>
    /// <param name="name">The name of the class without a prefix, like <c>Actor</c>.</param>
    /// <returns>
    ///     The class.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="name"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The package doesn't have a loaded class with the name or the search doesn't read.
    /// </exception>
    public UnrealClassSurface GetClass(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        return new UnrealClassSurface(_package.FindClass(name).Unwrap());
    }

    /// <summary>
    ///     Lists the loaded classes of the package.
    /// </summary>
    /// <returns>
    ///     The classes in the order of the object array.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     The object array doesn't read.
    /// </exception>
    [SuppressMessage("Design", "CA1024:Use properties where appropriate", Justification = "The lookups of every engine plugin are Get methods.")]
    public UnrealClassSurface[] GetClasses()
    {
        return [.. _package.GetClasses().Unwrap().Select(static klass => new UnrealClassSurface(klass))];
    }

    /// <summary>
    ///     Returns the name of the package.
    /// </summary>
    /// <returns>
    ///     The name.
    /// </returns>
    public override string ToString()
    {
        return _package.ToString();
    }

    /// <inheritdoc/>
    protected override Result<object?> GetMember(string name)
    {
        return _package.FindClass(name).Map(static klass => (object?)new UnrealClassSurface(klass));
    }
}
