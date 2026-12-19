using AslHelp.Plugins.Tests;
using Microsoft.CSharp;
using NUnit.Framework;
using System;
using System.CodeDom.Compiler;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;

namespace AslHelp.Plugins.Unreal.Tests;

public sealed class LiveSplitTests
{
    // The 1st script writes this line once it saw replaced.txt, which the test writes after it replaced the plugin file.
    private const string AfterReplaceLine = "[info] [Fixture] after replace: hp ";

    // The 1st script writes this line once it saw a change of hp and ran 300 updates.
    private const string DoneLine = "[info] [Fixture] done";

    // The 1st script writes this line when old.hp and current.hp differ for the 1st time.
    private const string HpChangedLine = "[info] [Fixture] hp changed";

    // The 2nd script writes this line after 300 updates of its own watcher list.
    private const string PdbDoneLine = "[info] [Pdb] done: hp ";

    private const string PluginFile = "asl-help-unreal";

    // The edited 2nd script writes this line in startup {} when it got the stand-in plugin.
    private const string ReloadLine = "reload: stand-in";

    private const string StandInSource = """public sealed class Plugin { public string Name { get { return "stand-in"; } } }""";

    private static readonly TimeSpan _pollInterval = TimeSpan.FromMilliseconds(250);

    // Wait 5 minutes, because the 1st compile of a script took 27 s on a busy machine.
    private static readonly TimeSpan _timeout = TimeSpan.FromMinutes(5);

    private Exception? _dllReplaceError;
    private bool _exited;
    private string? _folder;
    private string[] _lines = [];
    private string[] _pdbLines = [];
    private string? _profilePath;
    private bool _replaced;
    private Exception? _replaceError;
    private string[] _resultLines = [];

    // Run LiveSplit once for all tests, because each run copies the whole LiveSplit folder and starts the player.
    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        string liveSplit = LiveSplitFolder.BuildFolder();
        using var player = FixturePlayer.Lock();

        _folder = Path.Combine(Path.GetTempPath(), "AslHelp.Plugins.Unreal.Tests", Guid.NewGuid().ToString("N"));
        _profilePath = Environment.GetEnvironmentVariable("FIXTURES_UNREAL_PROFILE");

        // Delete the folder on a throw here, because NUnit skips OneTimeTearDown after a failed OneTimeSetUp.
        try
        {
            Run(liveSplit, player, _folder);
        }
        catch
        {
            OneTimeTearDown();
            throw;
        }
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        if (_folder is not null && Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    // The load from bytes reads only the merged file, so it doesn't need any other dll.
    [Test]
    public void Script_LoadsThePluginFromBytes_AttachesToThePlayer()
    {
        Assert.That(_lines, Has.One.EndsWith("unreal attach: ok"), Describe);
    }

    // The 2nd script passes the pdb bytes too and attaches on its own.
    [Test]
    public void Script_LoadsThePluginWithItsPdb_AttachesToThePlayer()
    {
        Assert.That(_pdbLines, Has.One.EndsWith("unreal attach: ok"), Describe);
    }

    // Each script loads its own copy of the bytes, so both copies read the player in 1 layout.
    [Test]
    public void Layout_2ScriptsWithTheirOwnCopy_BothFinish()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_lines, Has.One.EndsWith(DoneLine), Describe);
            Assert.That(_pdbLines, Has.One.Contains(PdbDoneLine), Describe);
        }
    }

    // The script doesn't set a profile, so the plugin detects the version, picks the shipped document and logs both.
    [Test]
    public void Script_WithoutAProfilePath_AttachesToThePlayer()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_lines, Has.One.EndsWith("unreal version: 4.19.2"), Describe);
            Assert.That(_lines, Has.One.EndsWith("facts: 4.19.2, Profiles/unreal4-4.18.3-win-x64-shipping.json"), Describe);
        }
    }

    // Chains from GWorld, from GEngine and from a live object of a class each give the value in the type of its property.
    [Test]
    public void Script_WatchesChainsFromGWorldGEngineAndAnInstance_MapsFixtureValues()
    {
        var values = _lines
            .Select(static line => Regex.Match(
                line,
                @"values: hp (\d+), intValue 1337, x 7, text hello-fixture, engine 1337, item (sword|shield), instance 1337$"))
            .FirstOrDefault(static match => match.Success);

        Assert.That(values is null ? 0 : int.Parse(values.Groups[1].Value, null), Is.InRange(1, 1000), Describe);
    }

    // The struct value reaches current and old with its members by name.
    [Test]
    public void Script_WatchesAStruct_ReadsCurrentAndOldMembers()
    {
        Assert.That(_lines, Has.One.EndsWith("struct: x 7, y 9, old x 7"), Describe);
    }

    // An index and a key each read 1 item.
    [Test]
    public void Script_WatchesAnArrayItemAndAMapKey_MapsThem()
    {
        Assert.That(_lines, Has.One.EndsWith("items: second 200, two 2, count 2"), Describe);
    }

    // The package, the class, the property and the chain each write their text.
    [Test]
    public void Script_UsesTheLookupTypes_LogsTheirText()
    {
        Assert.That(
            _lines,
            Has.One.Match(@"lookup: /Script/Fixture, FixtureItem, IntProperty Hp @ 0x\w+ \(4 bytes\), GWorld\.AuthorityGameMode\.FixtureData\.Hp$"),
            Describe);
    }

    // The extra document of the 2nd script wins over the shipped one for 4.19.2.
    [Test]
    public void Script_WithAnExtraProfileDocument_PicksIt()
    {
        Assume.That(_profilePath, Is.Not.Null, "Set FIXTURES_UNREAL_PROFILE to the profile document of the player to run this test.");

        Assert.That(_pdbLines, Has.One.EndsWith("[Pdb] profile name: " + _profilePath), Describe);
    }

    // Memory and Settings bind through dynamic on the merged plugin too.
    [Test]
    public void Script_UsesMemoryAndSettings_LogsTheModuleAndTheSetting()
    {
        Assert.That(_lines, Has.One.EndsWith("memory: " + FixturePlayer.ProcessName + ".exe, setting True"), Describe);
    }

    // The 2nd script keeps its own MemoryWatcherList with chain watchers of the plugin and a watcher of LiveSplit and only calls
    // UpdateAll(game). 23117 is the MZ at the start of the module.
    [Test]
    public void Script_WithItsOwnMemoryWatcherList_WatchesChains()
    {
        Assert.That(_pdbLines, Has.One.Match(@"classic: hp \d+, intValue 1337, header 23117, changed (True|False)$"), Describe);
    }

    // Read and Read<T> read a chain once in init {}, without a watcher.
    [Test]
    public void Script_ReadsAChainOnce_LogsTheValues()
    {
        Assert.That(_pdbLines, Has.One.EndsWith("read: 1337, 7"), Describe);
    }

    // A watcher, Timer, Memory.Read<T> and a file watcher bind through dynamic. 23117 is the MZ at the start of the module.
    [Test]
    public void Script_UsesTheOtherSurfaceTypes_LogsTheirValues()
    {
        Assert.That(_lines, Has.One.Match(@"surface: changed (True|False), phase NotRunning, header 23117, file fixture\.jsonc$"), Describe);
    }

    // The fixture changes Hp while it runs, so old and current differ on some update.
    [Test]
    public void Script_ComparesOldAndCurrent_SeesHpChange()
    {
        Assert.That(_lines, Has.One.EndsWith(HpChangedLine), Describe);
    }

    // Read of the misspelled member in init {} throws with the class and the member, because FixtureData is there by then.
    [Test]
    public void Script_MisspellsAMember_ThrowsInInitWithTheReason()
    {
        Assert.That(_lines.Where(static line => line.Contains("typo: ")), Has.One.Contains("FixtureData").And.Contains("Hpp"), Describe);
    }

    // A load from bytes doesn't keep the file open, so a new build replaces it while both scripts run.
    [Test]
    public void PluginFile_WhileTheScriptRuns_CanBeReplaced()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_replaced, Is.True, Describe);
            Assert.That(_replaceError, Is.Null, Describe);
        }
    }

    // LiveSplit loads every Components/*.dll with Assembly.UnsafeLoadFrom and keeps it open until it exits, so the plugin file
    // doesn't have an extension.
    [Test]
    public void PluginFile_WithTheDllExtension_IsLockedByLiveSplit()
    {
        Assert.That(_dllReplaceError, Is.InstanceOf<IOException>(), Describe);
    }

    // An edited script loads the new file and the 1st script keeps the old bytes.
    [Test]
    public void Script_EditedAfterTheReplace_LoadsTheNewFile()
    {
        using (Assert.EnterMultipleScope())
        {
            // 1 write can reload the script twice, so the line can show up twice.
            Assert.That(_resultLines, Does.Contain(ReloadLine), Describe);
            Assert.That(_lines, Has.One.Contains(AfterReplaceLine), Describe);
        }
    }

    private string Describe()
    {
        return $"""
            LiveSplit exited: {_exited}
            replace: {_replaceError}
            replace of the .dll: {_dllReplaceError}
            result.txt:
            {string.Join("\n", _resultLines)}
            fixture.log:
            {string.Join("\n", _lines)}
            pdb/pdb.log:
            {string.Join("\n", _pdbLines)}
            """;
    }

    private void Run(string liveSplit, FixturePlayer player, string folder)
    {
        string copy = Path.Combine(folder, "LiveSplit");
        LiveSplitFolder.Copy(liveSplit, copy);
        string components = Path.Combine(copy, "Components");
        CopyPlugin(components);

        string standInPath = CompileStandIn(Path.Combine(folder, "stand-in.dll"));
        string lockProbePath = Path.Combine(components, "lock-probe.dll");
        File.Copy(standInPath, lockProbePath);

        string resultPath = Path.Combine(folder, "result.txt");
        string replacedPath = Path.Combine(folder, "replaced.txt");
        string scriptPath = Path.Combine(folder, "fixture.asl");
        string logPath = Path.Combine(folder, "fixture.log");
        File.WriteAllText(scriptPath, Script(resultPath, replacedPath));
        File.WriteAllText(Path.Combine(folder, "fixture.jsonc"), Options("Fixture", "fixture.log", profilePath: null));

        string pdbFolder = Path.Combine(folder, "pdb");
        Directory.CreateDirectory(pdbFolder);
        string pdbScriptPath = Path.Combine(pdbFolder, "pdb.asl");
        string pdbLogPath = Path.Combine(pdbFolder, "pdb.log");
        File.WriteAllText(pdbScriptPath, PdbScript(resultPath));
        File.WriteAllText(Path.Combine(pdbFolder, "pdb.jsonc"), Options("Pdb", "pdb.log", _profilePath));

        string layoutPath = Path.Combine(folder, "layout.lsl");
        File.WriteAllText(layoutPath, LiveSplitFolder.Layout(scriptPath, pdbScriptPath));

        _ = player.Start();
        using var process = LiveSplitFolder.Start(copy, layoutPath);

        try
        {
            if (!WaitUntil(process, logPath, pdbLogPath, resultPath, BothDone))
            {
                return;
            }

            _dllReplaceError = Replace(standInPath, lockProbePath);
            _replaceError = Replace(standInPath, Path.Combine(components, PluginFile));
            _replaced = true;
            File.WriteAllText(replacedPath, "");
            File.WriteAllText(pdbScriptPath, ReloadScript(resultPath));

            _ = WaitUntil(process, logPath, pdbLogPath, resultPath, ReloadDone);
        }
        finally
        {
            _exited = process.HasExited;
            LiveSplitFolder.Stop(process);
        }
    }

    private bool BothDone()
    {
        return _lines.Any(static line => line.EndsWith(DoneLine, StringComparison.Ordinal))
            && _pdbLines.Any(static line => line.Contains(PdbDoneLine));
    }

    private bool ReloadDone()
    {
        return _resultLines.Contains(ReloadLine) && _lines.Any(static line => line.Contains(AfterReplaceLine));
    }

    private bool WaitUntil(Process process, string logPath, string pdbLogPath, string resultPath, Func<bool> done)
    {
        var clock = Stopwatch.StartNew();

        while (true)
        {
            _lines = LiveSplitFolder.ReadLines(logPath);
            _pdbLines = LiveSplitFolder.ReadLines(pdbLogPath);
            _resultLines = LiveSplitFolder.ReadLines(resultPath);

            if (done())
            {
                return true;
            }

            if (process.HasExited || clock.Elapsed > _timeout)
            {
                return false;
            }

            Thread.Sleep(_pollInterval);
        }
    }

    private static Exception? Replace(string source, string target)
    {
        try
        {
            File.Copy(source, target, overwrite: true);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ex;
        }
    }

    // Copy the merged file without an extension and its pdb, like a user does.
    private static void CopyPlugin(string components)
    {
        string merged = Path.Combine(TestContext.CurrentContext.TestDirectory, "merged", PluginFile);

        File.Copy(merged + ".dll", Path.Combine(components, PluginFile));
        File.Copy(merged + ".pdb", Path.Combine(components, PluginFile + ".pdb"));
    }

    // Compile a Plugin type with only a Name property, so the edited script shows which file it loaded. A copy at
    // Components/lock-probe.dll shows the lock of the component scan, so the scan never loads the real plugin.
    private static string CompileStandIn(string path)
    {
        using CSharpCodeProvider provider = new();
        CompilerParameters parameters = new([], path);

        var results = provider.CompileAssemblyFromSource(parameters, StandInSource);
        Assert.That(results.Errors.HasErrors, Is.False, () => string.Join("\n", results.Errors.Cast<CompilerError>()));

        return path;
    }

    // Write startup errors to a file, because LiveSplit only logs a failed action to its own log. init {} throws on
    // purpose until the attach works, so LiveSplit runs it again.
    private static string Script(string resultPath, string replacedPath)
    {
        return $$"""
            state("{{FixturePlayer.ProcessName}}") { }

            startup
            {
                try
                {
                    vars.AslHelp = Assembly.Load(File.ReadAllBytes("Components/{{PluginFile}}")).CreateInstance("Plugin");
                    vars.AslHelp.Initialize("fixture.jsonc");
                    vars.AslHelp.Settings.Add(new Dictionary<string, string> { { "split", "Split" } });
                    vars.Options = vars.AslHelp.WatchFile("fixture.jsonc");
                    vars.Done = false;
                    vars.HpChanged = false;
                    vars.AfterReplace = false;
                    vars.Ticks = 0;
                }
                catch (Exception ex)
                {
                    File.AppendAllText(@"{{resultPath}}", "startup error: " + ex + "\r\n");
                }
            }

            init
            {
                var data = vars.AslHelp.Unreal.GWorld.AuthorityGameMode.FixtureData;
                vars.AslHelp.Watchers["hp"] = data.Hp;
                vars.AslHelp.Watchers["intValue"] = data.IntValue;
                vars.AslHelp.Watchers["x"] = data.Coord.X;
                vars.AslHelp.Watchers["text"] = data.StringValue;
                vars.AslHelp.Watchers["coord"] = data.Coord;
                vars.AslHelp.Watchers["second"] = data.IntArray[1];
                vars.AslHelp.Watchers["two"] = data.Dict["two"];
                vars.AslHelp.Watchers["count"] = data.Items.Count;
                vars.AslHelp.Watchers["engine"] = vars.AslHelp.Unreal.GEngine.GameViewport.World.AuthorityGameMode.FixtureData.IntValue;
                var package = vars.AslHelp.Unreal.GetPackage("/Script/Fixture");
                var itemClass = package.GetClass("FixtureItem");
                vars.AslHelp.Watchers["item"] = itemClass.GetInstances()[0].ItemName;
                vars.AslHelp.Watchers["instance"] = package.FixtureData.GetInstances()[0].IntValue;

                try
                {
                    vars.AslHelp.Read(data.Hpp);
                }
                catch (InvalidOperationException ex)
                {
                    vars.Log("typo: " + ex.Message);
                }

                vars.Log("lookup: " + package + ", " + itemClass + ", " + package.FixtureData.GetProperty("Hp") + ", " + data.Hp);
                vars.Log("facts: " + vars.AslHelp.Unreal.EngineVersion + ", " + vars.AslHelp.Unreal.ProfileName);
                vars.Module = vars.AslHelp.Memory.MainModule.Name;
                vars.AslHelp.Load();
            }

            update
            {
                vars.AslHelp.Update();
                vars.AslHelp.Watchers.MapTo(current);
                vars.Ticks++;

                if (vars.Ticks == 1)
                {
                    vars.LogFormat(
                        "values: hp {0}, intValue {1}, x {2}, text {3}, engine {4}, item {5}, instance {6}",
                        current.hp, current.intValue, current.x, current.text, current.engine, current.item, current.instance);
                    vars.Log("items: second " + current.second + ", two " + current.two + ", count " + current.count);
                    vars.Log("memory: " + vars.Module + ", setting " + settings["split"]);
                    vars.LogFormat(
                        "surface: changed {0}, phase {1}, header {2}, file {3}",
                        vars.AslHelp.Watchers["hp"].Changed,
                        vars.AslHelp.Timer.Phase,
                        vars.AslHelp.Memory.Read<short>(0),
                        Path.GetFileName(vars.Options.Path));
                }
                else if (vars.Ticks == 2)
                {
                    vars.Log("struct: x " + current.coord.X + ", y " + current.coord.Y + ", old x " + old.coord.X);
                }
                else if (!vars.HpChanged && old.hp != current.hp)
                {
                    vars.HpChanged = true;
                    vars.Log("hp changed");
                }

                if (!vars.Done && vars.HpChanged && vars.Ticks >= 300)
                {
                    vars.Done = true;
                    vars.Log("done");
                }

                if (vars.Done && !vars.AfterReplace && File.Exists(@"{{replacedPath}}"))
                {
                    vars.AfterReplace = true;
                    vars.Log("after replace: hp " + current.hp);
                }
            }

            exit
            {
                vars.AslHelp.Exit();
            }

            shutdown
            {
                vars.AslHelp.Shutdown();
            }
            """;
    }

    // Load the plugin with the debug line of the readme, which also passes the pdb. The script keeps its watchers in its own MemoryWatcherList.
    private static string PdbScript(string resultPath)
    {
        return $$"""
            state("{{FixturePlayer.ProcessName}}") { }

            startup
            {
                try
                {
                    vars.AslHelp = Assembly.Load(
                        File.ReadAllBytes("Components/{{PluginFile}}"),
                        File.ReadAllBytes("Components/{{PluginFile}}.pdb")).CreateInstance("Plugin");
                    vars.AslHelp.Initialize("pdb.jsonc");
                    vars.Ticks = 0;
                }
                catch (Exception ex)
                {
                    File.AppendAllText(@"{{resultPath}}", "pdb startup error: " + ex + "\r\n");
                }
            }

            init
            {
                var data = vars.AslHelp.Unreal.GWorld.AuthorityGameMode.FixtureData;
                var hp = vars.AslHelp.Watch(data.Hp);
                hp.Name = "hp";
                var intValue = vars.AslHelp.Watch(data.IntValue);
                intValue.Name = "intValue";
                vars.Watchers = new MemoryWatcherList { hp, intValue, new MemoryWatcher<short>(new DeepPointer(0)) { Name = "header" } };
                vars.Log("read: " + vars.AslHelp.Read<int>(data.IntValue) + ", " + vars.AslHelp.Read(data.Coord).X);
                vars.Log("profile name: " + vars.AslHelp.Unreal.ProfileName);
            }

            update
            {
                vars.Watchers.UpdateAll(game);
                vars.Ticks++;

                if (vars.Ticks == 2)
                {
                    vars.Log(
                        "classic: hp " + vars.Watchers["hp"].Current + ", intValue " + vars.Watchers["intValue"].Current
                            + ", header " + vars.Watchers["header"].Current + ", changed " + vars.Watchers["hp"].Changed);
                }

                if (vars.Ticks == 300)
                {
                    vars.Log("done: hp " + vars.Watchers["hp"].Current);
                }
            }

            exit
            {
                vars.AslHelp.Exit();
            }

            shutdown
            {
                vars.AslHelp.Shutdown();
            }
            """;
    }

    // The edited 2nd script only loads the file again and writes the name of the plugin it got.
    private static string ReloadScript(string resultPath)
    {
        return $$"""
            state("{{FixturePlayer.ProcessName}}") { }

            startup
            {
                vars.AslHelp = Assembly.Load(File.ReadAllBytes("Components/{{PluginFile}}")).CreateInstance("Plugin");
                File.AppendAllText(@"{{resultPath}}", "reload: " + vars.AslHelp.Name + "\r\n");
            }
            """;
    }

    // Pass the profile document as an extra document, so the plugin picks it over the shipped one.
    private static string Options(string gameName, string logFile, string? profilePath)
    {
        string profiles = profilePath is null ? "[]" : $"[ {JsonSerializer.Serialize(profilePath)} ]";

        return $$"""
            {
                "gameName": "{{gameName}}",
                "logFiles": [ { "path": "{{logFile}}" } ],
                "unreal": { "profiles": {{profiles}} },
            }
            """;
    }
}
