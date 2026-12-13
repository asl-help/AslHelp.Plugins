using AslHelp.Plugins.Hosting;
using NUnit.Framework;
using System;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;

namespace AslHelp.Plugins.Tests.Hosting;

public sealed class ComponentAssembliesTests
{
    private string _root = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "AslHelp.Plugins.Tests", Guid.NewGuid().ToString("N"));
    }

    // Leave the folder when the app domain still keeps the dll open, because .NET Framework never unloads it.
    [TearDown]
    public void TearDown()
    {
        try
        {
            Directory.Delete(_root, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    // A request for another version of an assembly loaded from a Components folder returns the loaded assembly.
    [Test]
    public void Register_ARequestForAnAssemblyInComponents_ReturnsTheLoadedAssembly()
    {
        var component = Assembly.LoadFrom(SaveAssembly("Player.Component", Path.Combine(_root, "Components")));
        ComponentAssemblies.Register();
        ComponentAssemblies.Register();

        var loaded = Assembly.Load("Player.Component, Version=9.9.9.9, Culture=neutral, PublicKeyToken=null");

        Assert.That(loaded, Is.SameAs(component));
    }

    // A loaded assembly outside a Components folder, like the plugin loaded from bytes, doesn't answer a request.
    [Test]
    public void Register_ARequestForAnAssemblyOutsideComponents_ThrowsFileNotFound()
    {
        _ = AssemblyBuilder.DefineDynamicAssembly(new("Player.Outside"), AssemblyBuilderAccess.Run);
        ComponentAssemblies.Register();

        Assert.That(
            () => Assembly.Load("Player.Outside, Version=9.9.9.9, Culture=neutral, PublicKeyToken=null"),
            Throws.TypeOf<FileNotFoundException>());
    }

    // The handler only returns loaded assemblies, so a load of an unknown name still throws.
    [Test]
    public void Register_ARequestForAnAssemblyThatIsNotLoaded_ThrowsFileNotFound()
    {
        ComponentAssemblies.Register();

        Assert.That(() => Assembly.Load("Player.Missing"), Throws.TypeOf<FileNotFoundException>());
    }

    private static string SaveAssembly(string name, string folder)
    {
        Directory.CreateDirectory(folder);
        string fileName = $"{name}.dll";

        var builder = AppDomain.CurrentDomain.DefineDynamicAssembly(new(name), AssemblyBuilderAccess.Save, folder);
        _ = builder.DefineDynamicModule(name, fileName);
        builder.Save(fileName);

        return Path.Combine(folder, fileName);
    }
}
