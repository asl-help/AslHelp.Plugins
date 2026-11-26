using AslHelp.Engines.Unreal;
using AslHelp.Plugins.Tests;
using NUnit.Framework;
using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Resources;
using System.Runtime.InteropServices;
using System.Xml.Linq;

namespace AslHelp.Plugins.Unreal.Tests;

public sealed class MergedPluginTests
{
    private Assembly? _merged;

    private static string DllPath => Path.Combine(TestContext.CurrentContext.TestDirectory, "merged", "asl-help-unreal.dll");

    private static string PdbPath => Path.ChangeExtension(DllPath, ".pdb");

    // Load the file the way the script line does.
    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _merged = Assembly.Load(File.ReadAllBytes(DllPath));
    }

    // A copy loaded from bytes is its own assembly, so its Plugin isn't the one of the project reference.
    [Test]
    public void Load_FromBytes_CreatesThePlugin()
    {
        object? plugin = _merged!.CreateInstance("Plugin");

        Assert.That(plugin?.GetType(), Is.Not.Null.And.Not.EqualTo(typeof(Plugin)));
    }

    // An AslHelp reference would fail in LiveSplit, because the AslHelp dlls aren't next to LiveSplit.exe. LiveSplit ships its
    // own assemblies, so the merge leaves them as references.
    [Test]
    public void References_AfterTheMerge_ListLiveSplitButNoAslHelpAssembly()
    {
        string[] names = [.. _merged!.GetReferencedAssemblies().Select(static name => name.Name)];
        string[] liveSplitTypes =
        [
            .. _merged.GetTypes()
                .Select(static type => type.FullName)
                .Where(static name => name.StartsWith("LiveSplit.", StringComparison.Ordinal)),
        ];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(names, Has.None.StartsWith("AslHelp."));
            Assert.That(names, Is.SupersetOf(["LiveSplit.Core", "LiveSplit.ScriptableAutoSplit", "LiveSplit.View", "System.Text.Json"]));
            Assert.That(liveSplitTypes, Is.Empty);
        }
    }

    // A reference resolves in the framework, next to LiveSplit.exe or in Components, where LiveSplit loads LiveSplit.ScriptableAutoSplit
    // from. A signed reference needs the same version or a redirect next to LiveSplit.exe. An unsigned reference binds by name.
    [Test]
    public void References_InLiveSplit_ResolveNextToLiveSplitInComponentsOrInTheFramework()
    {
        string liveSplit = LiveSplitFolder.BuildFolder();
        var redirects = Redirects(Path.Combine(liveSplit, "LiveSplit.exe.config"));

        var missing = _merged!.GetReferencedAssemblies()
            .Where(name => !File.Exists(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), name.Name + ".dll")))
            .Where(name => !File.Exists(Path.Combine(liveSplit, "Components", name.Name + ".dll")))
            .Where(name =>
            {
                string file = Path.Combine(liveSplit, name.Name + ".dll");
                return !File.Exists(file)
                    || (name.GetPublicKeyToken() is { Length: > 0 }
                        && AssemblyName.GetAssemblyName(file).Version != name.Version
                        && !redirects.Contains(name.Name));
            })
            .Select(static name => name.FullName);

        Assert.That(missing, Is.Empty);
    }

    // The LiveSplit references of the merged plugin and the assemblies of the LiveSplit build aren't signed, so .NET Framework binds
    // them by name and ignores the version.
    [Test]
    public void LiveSplitReferences_AndTheAssembliesOfTheLiveSplitBuild_AreNotSigned()
    {
        string liveSplit = LiveSplitFolder.BuildFolder();

        var references = _merged!.GetReferencedAssemblies()
            .Where(static name => name.Name.StartsWith("LiveSplit.", StringComparison.Ordinal))
            .ToArray();
        var shipped = references
            .Select(name => new[] { liveSplit, Path.Combine(liveSplit, "Components") }
                .Select(folder => Path.Combine(folder, name.Name + ".dll"))
                .First(File.Exists))
            .Select(AssemblyName.GetAssemblyName)
            .ToArray();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                references.Select(static name => name.Name),
                Is.EquivalentTo(["LiveSplit.Core", "LiveSplit.ScriptableAutoSplit", "LiveSplit.View"]));
            Assert.That(references.Concat(shipped).Select(static name => name.GetPublicKeyToken() ?? []), Has.All.Empty);
        }
    }

    // ILRepack drops a 2nd resource with the same name, so the SR of each of the 7 merged assemblies has its own resource name.
    [Test]
    public void SR_OfEveryMergedAssembly_ReadsItsResources()
    {
        var resourceManagers = _merged!.GetTypes()
            .Where(static type => type.Name == "SR")
            .Select(static type => (ResourceManager)type.GetProperty("ResourceManager", BindingFlags.Static | BindingFlags.Public)!.GetValue(null)!)
            .ToArray();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(resourceManagers, Has.Length.EqualTo(7));
            Assert.That(
                resourceManagers.Select(static manager => manager.GetResourceSet(CultureInfo.InvariantCulture, true, true)?.Cast<DictionaryEntry>()),
                Has.All.Not.Empty);
        }
    }

    // The plugin attaches without a profile path, so the documents of AslHelp.Engines.Unreal stay resources of the merged file.
    [Test]
    public void Resources_AfterTheMerge_HaveEveryShippedProfile()
    {
        string[] shipped = [.. typeof(UnrealGame).Assembly.GetManifestResourceNames().Where(IsProfile)];
        string[] merged = [.. _merged!.GetManifestResourceNames().Where(IsProfile)];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(shipped, Is.Not.Empty);
            Assert.That(merged, Is.EquivalentTo(shipped));
        }
    }

    // The types a script reaches through dynamic stay public and the types of the engine library become internal.
    [Test]
    public void PublicTypes_AfterTheMerge_AreTheScriptSurface()
    {
        string[] names = [.. _merged!.GetExportedTypes().Select(static type => type.FullName)];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                names,
                Is.SupersetOf(
                [
                    "Plugin",
                    // IWatcherSource of a chain returns it, so the watcher base of AslHelp.Memory stays public.
                    "AslHelp.Memory.Watching.Watcher`1",
                    // Only its MergePluginPublicType item in eng/MergePlugin.targets keeps the type of vars.LogFormat public.
                    "AslHelp.Plugins.Logging.LogFormatWriter",
                    "AslHelp.Plugins.Members.DynamicMembers",
                    "AslHelp.Plugins.Members.MemberChain",
                    // A script only gets it as an object in current, so its MergePluginPublicType item keeps it public.
                    "AslHelp.Plugins.Members.StructMembers",
                    // PluginModules derives from it, so a script reaches its Keys and TryGetValue.
                    "AslHelp.Collections.LazyKeyedCollection`2",
                    "AslHelp.Plugins.PluginBase",
                    "AslHelp.Plugins.PluginMemory",
                    "AslHelp.Plugins.PluginModule",
                    "AslHelp.Plugins.PluginModules",
                    "AslHelp.Plugins.Settings.SettingsBuilder",
                    "AslHelp.Plugins.Timing.PluginTimer",
                    "AslHelp.Plugins.Unreal.UnrealClassSurface",
                    "AslHelp.Plugins.Unreal.UnrealPackageSurface",
                    "AslHelp.Plugins.Unreal.UnrealPropertySurface",
                    "AslHelp.Plugins.Unreal.UnrealSurface",
                    "AslHelp.Plugins.Watching.FileWatcher",
                    "AslHelp.Plugins.Watching.PluginStringWatcher",
                    "AslHelp.Plugins.Watching.PluginWatcher",
                    "AslHelp.Plugins.Watching.PluginWatcher`1",
                    "AslHelp.Plugins.Watching.WatcherRegistry",
                ]));
            Assert.That(
                names,
                Has.None.EqualTo("AslHelp.Engines.Unreal.UnrealGame")
                    .And.None.EqualTo("AslHelp.Engines.Unreal.UnrealProfile")
                    .And.None.EqualTo("AslHelp.Engines.Unreal.Paths.UnrealPath")
                    .And.None.EqualTo("AslHelp.Options.Binding.OptionsBinder")
                    .And.None.EqualTo("AslHelp.Memory.Watching.MemoryWatcher`1"));
        }
    }

    // The debug line of the readme passes the pdb bytes, so an exception from the merged code shows the file and line.
    [Test]
    public void Load_WithThePdb_GivesLinesInStackTraces()
    {
        var merged = Assembly.Load(File.ReadAllBytes(DllPath), File.ReadAllBytes(PdbPath));
        dynamic plugin = merged.CreateInstance("Plugin")!;

        var ex = Assert.Throws<InvalidOperationException>(() => plugin.Update());

        Assert.That(ex!.StackTrace, Does.Contain("PluginBase.cs:line"));
    }

    private static bool IsProfile(string resourceName)
    {
        return resourceName.StartsWith("Profiles/", StringComparison.Ordinal);
    }

    private static string[] Redirects(string configPath)
    {
        XNamespace binding = "urn:schemas-microsoft-com:asm.v1";

        return
        [
            .. XDocument.Load(configPath)
                .Descendants(binding + "dependentAssembly")
                .Where(dependent => dependent.Element(binding + "bindingRedirect") is not null)
                .Select(dependent => (string)dependent.Element(binding + "assemblyIdentity")!.Attribute("name")!),
        ];
    }
}
