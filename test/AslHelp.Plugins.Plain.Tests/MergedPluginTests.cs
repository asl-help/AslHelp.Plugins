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

namespace AslHelp.Plugins.Plain.Tests;

public sealed class MergedPluginTests
{
    private Assembly? _merged;

    private static string DllPath => Path.Combine(TestContext.CurrentContext.TestDirectory, "merged", "asl-help-plain.dll");

    // Load the file the way the script line does.
    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _merged = Assembly.Load(File.ReadAllBytes(DllPath));
    }

    // The plugin without an engine only has the members of the base, so it doesn't have an Unreal surface or Unreal types.
    [Test]
    public void Load_FromBytes_CreatesAPluginWithoutAnEngine()
    {
        var plugin = _merged!.CreateInstance("Plugin")?.GetType();
        string[] names = [.. _merged.GetTypes().Select(static type => type.FullName)];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(plugin?.BaseType?.FullName, Is.EqualTo("AslHelp.Plugins.PluginBase"));
            Assert.That(plugin?.GetMember("Unreal") ?? [], Is.Empty);
            Assert.That(names, Has.None.Contains(".Unreal"));
            Assert.That(_merged.GetReferencedAssemblies().Select(static name => name.Name), Has.None.StartsWith("AslHelp."));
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

    // ILRepack drops a 2nd resource with the same name, so the SR of each of the 8 merged assemblies has its own resource name.
    [Test]
    public void SR_OfEveryMergedAssembly_ReadsItsResources()
    {
        var resourceManagers = _merged!.GetTypes()
            .Where(static type => type.Name == "SR")
            .Select(static type => (ResourceManager)type.GetProperty("ResourceManager", BindingFlags.Static | BindingFlags.Public)!.GetValue(null)!)
            .ToArray();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(resourceManagers, Has.Length.EqualTo(8));
            Assert.That(
                resourceManagers.Select(static manager => manager.GetResourceSet(CultureInfo.InvariantCulture, true, true)?.Cast<DictionaryEntry>()),
                Has.All.Not.Empty);
        }
    }

    // The MergePluginPublicType items keep the script surface public without an engine too. The types under the surface stay internal.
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
                    "AslHelp.Plugins.Logging.LogFormatWriter",
                    "AslHelp.Plugins.Members.DynamicMembers",
                    "AslHelp.Plugins.Members.MemberChain",
                    "AslHelp.Plugins.Members.StructMembers",
                    "AslHelp.Plugins.PluginBase",
                    "AslHelp.Plugins.PluginFunction",
                    "AslHelp.Plugins.PluginMemory",
                    "AslHelp.Plugins.PluginModule",
                    "AslHelp.Plugins.PluginModules",
                    "AslHelp.Plugins.Settings.SettingsBuilder",
                    "AslHelp.Plugins.Timing.PluginTimer",
                    "AslHelp.Plugins.Watching.FileWatcher",
                    "AslHelp.Plugins.Watching.PluginArrayWatcher`1",
                    "AslHelp.Plugins.Watching.PluginStringWatcher",
                    "AslHelp.Plugins.Watching.PluginWatcher",
                    "AslHelp.Plugins.Watching.PluginWatcher`1",
                    "AslHelp.Plugins.Watching.WatcherRegistry",
                ]));
            Assert.That(
                names,
                Has.None.EqualTo("AslHelp.Options.OptionsReader")
                    .And.None.EqualTo("AslHelp.Memory.Watching.MemoryWatcher`1"));
        }
    }

    // The merge leaves the assemblies LiveSplit ships as references, because the plugin uses the copies LiveSplit loaded.
    [Test]
    public void References_AfterTheMerge_ListLiveSplit()
    {
        string[] names = [.. _merged!.GetReferencedAssemblies().Select(static name => name.Name)];

        Assert.That(names, Is.SupersetOf(["LiveSplit.Core", "LiveSplit.ScriptableAutoSplit", "System.Text.Json"]));
    }

    // The debug line of the readme passes the pdb bytes, so an exception from the merged code shows the file and line.
    [Test]
    public void Load_WithThePdb_GivesLinesInStackTraces()
    {
        string pdbPath = Path.ChangeExtension(DllPath, ".pdb");
        var merged = Assembly.Load(File.ReadAllBytes(DllPath), File.ReadAllBytes(pdbPath));
        dynamic plugin = merged.CreateInstance("Plugin")!;

        var ex = Assert.Throws<InvalidOperationException>(() => plugin.Update());

        Assert.That(ex!.StackTrace, Does.Contain("PluginBase.cs:line"));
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
