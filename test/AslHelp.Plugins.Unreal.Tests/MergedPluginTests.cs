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

    // An AslHelp reference would fail in LiveSplit, because the AslHelp dlls aren't next to LiveSplit.exe.
    [Test]
    public void References_AfterTheMerge_ListSystemTextJsonButNoAslHelpAssembly()
    {
        string[] names = [.. _merged!.GetReferencedAssemblies().Select(static name => name.Name)];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(names, Has.None.StartsWith("AslHelp."));
            Assert.That(names, Does.Contain("System.Text.Json"));
        }
    }

    // A reference resolves in the framework or next to LiveSplit.exe with the same version or a redirect.
    [Test]
    public void References_InLiveSplit_ResolveNextToLiveSplitOrInTheFramework()
    {
        string liveSplit = LiveSplitFolder.BuildFolder();
        var redirects = Redirects(Path.Combine(liveSplit, "LiveSplit.exe.config"));

        var missing = _merged!.GetReferencedAssemblies()
            .Where(name => !File.Exists(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), name.Name + ".dll")))
            .Where(name =>
            {
                string file = Path.Combine(liveSplit, name.Name + ".dll");
                return !File.Exists(file) || (AssemblyName.GetAssemblyName(file).Version != name.Version && !redirects.Contains(name.Name));
            })
            .Select(static name => name.FullName);

        Assert.That(missing, Is.Empty);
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
                    "AslHelp.Memory.Watching.ArrayWatcher`1",
                    "AslHelp.Memory.Watching.MemoryWatcher`1",
                    "AslHelp.Memory.Watching.StringWatcher",
                    "AslHelp.Memory.Watching.Watcher`1",
                    // Only its MergePluginPublicType item in eng/MergePlugin.targets keeps the type of vars.LogFormat public.
                    "AslHelp.Plugins.Logging.LogFormatWriter",
                    "AslHelp.Plugins.Members.DynamicMembers",
                    "AslHelp.Plugins.Members.MemberChain",
                    // A script only gets it as an object in current, so its MergePluginPublicType item keeps it public.
                    "AslHelp.Plugins.Members.StructMembers",
                    "AslHelp.Plugins.PluginBase",
                    "AslHelp.Plugins.PluginMemory",
                    "AslHelp.Plugins.PluginModule",
                    "AslHelp.Plugins.Settings.SettingsBuilder",
                    "AslHelp.Plugins.Timing.PluginTimer",
                    "AslHelp.Plugins.Unreal.UnrealClassSurface",
                    "AslHelp.Plugins.Unreal.UnrealPackageSurface",
                    "AslHelp.Plugins.Unreal.UnrealPropertySurface",
                    "AslHelp.Plugins.Unreal.UnrealSurface",
                    "AslHelp.Plugins.Watching.FileWatcher",
                    "AslHelp.Plugins.Watching.WatcherRegistry",
                ]));
            Assert.That(
                names,
                Has.None.EqualTo("AslHelp.Engines.Unreal.UnrealGame")
                    .And.None.EqualTo("AslHelp.Engines.Unreal.UnrealProfile")
                    .And.None.EqualTo("AslHelp.Engines.Unreal.Paths.UnrealPath")
                    .And.None.EqualTo("AslHelp.Options.Binding.OptionsBinder"));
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
