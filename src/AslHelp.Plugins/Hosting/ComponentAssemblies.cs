using System;
using System.IO;
using System.Reflection;

namespace AslHelp.Plugins.Hosting;

/// <summary>
///     Binds the references of the plugin to the assemblies LiveSplit loaded from <c>Components</c>, like
///     LiveSplit.ScriptableAutoSplit.
/// </summary>
/// <remarks>
///     LiveSplit loads each component with <c>Assembly.UnsafeLoadFrom</c>. .NET Framework doesn't look in that folder for a
///     reference of an assembly loaded from bytes and doesn't bind a reference to an assembly loaded from a path, so the
///     handler returns the loaded assembly with the same name from a <c>Components</c> folder. LiveSplit doesn't sign its
///     assemblies, so the version doesn't matter.
/// </remarks>
internal static class ComponentAssemblies
{
    private const string ComponentsFolderName = "Components";

    // Mark the app domain, because each load from bytes is a copy with its own statics and would add 1 more handler.
    private const string RegisteredKey = "AslHelp.Plugins.ComponentAssemblies";

    /// <summary>
    ///     Adds the handler to the current app domain, once per app domain.
    /// </summary>
    public static void Register()
    {
        var domain = AppDomain.CurrentDomain;
        if (domain.GetData(RegisteredKey) is not null)
        {
            return;
        }

        domain.AssemblyResolve += Resolve;
        domain.SetData(RegisteredKey, true);
    }

    private static Assembly? Resolve(object? sender, ResolveEventArgs args)
    {
        string? name = new AssemblyName(args.Name).Name;

        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (assembly.GetName().Name == name && IsComponent(assembly))
            {
                return assembly;
            }
        }

        return null;
    }

    // Leave out assemblies loaded from bytes or created at run time, because they aren't in a folder.
    private static bool IsComponent(Assembly assembly)
    {
        if (assembly.IsDynamic || assembly.Location.Length == 0)
        {
            return false;
        }

        string folder = Path.GetFileName(Path.GetDirectoryName(assembly.Location));

        return string.Equals(folder, ComponentsFolderName, StringComparison.OrdinalIgnoreCase);
    }
}
