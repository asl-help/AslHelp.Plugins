using AslHelp.Engines.Unreal;
using System;

namespace AslHelp.Plugins.Unreal;

/// <summary>
///     Provides a property of a class to a script with the offset of its value in an object.
/// </summary>
public sealed class UnrealPropertySurface
{
    private readonly UnrealProperty _property;

    /// <summary>
    ///     Initializes a new instance of the <see cref="UnrealPropertySurface"/> class.
    /// </summary>
    /// <param name="property">The property.</param>
    internal UnrealPropertySurface(UnrealProperty property)
    {
        _property = property;
    }

    /// <summary>
    ///     Gets the address of the property.
    /// </summary>
    public IntPtr Address => PluginMemory.ToIntPtr(_property.Address);

    /// <summary>
    ///     Gets the class of the property without a prefix, like <c>IntProperty</c>.
    /// </summary>
    public string ClassName => _property.ClassName;

    /// <summary>
    ///     Gets the size in bytes of 1 element of the value.
    /// </summary>
    public int ElementSize => _property.ElementSize;

    /// <summary>
    ///     Gets the name of the property.
    /// </summary>
    public string Name => _property.Name;

    /// <summary>
    ///     Gets the offset of the value in an object.
    /// </summary>
    public int Offset => _property.Offset;

    /// <summary>
    ///     Returns the kind, the name, the offset and the element size of the property.
    /// </summary>
    /// <returns>
    ///     The text, like <c>IntProperty Hp @ 0x88 (4 bytes)</c>.
    /// </returns>
    public override string ToString()
    {
        return _property.ToString();
    }
}
