using Microsoft.CSharp;
using NUnit.Framework;
using System;
using System.CodeDom.Compiler;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace AslHelp.Plugins.Tests;

public sealed class LiveSplitTests
{
    // LiveSplit writes this error line because the 2nd script calls Initialize() in its 1st update {} without a catch. The
    // message and its frames follow on the same line, because the log file writes the line breaks of a message as \r\n.
    private const string ErrorLine = "[fail] [Live] Exception thrown: 'System.InvalidOperationException' in 'update' method:";

    // The 2nd script writes this line to its log file in startup {}. The file is at the trace level, so the action and the
    // line of the script follow.
    private const string LogLine = "[info] [Live] startup: done (startup @ live.asl:";

    // The script writes this line on its 1st update with the values of the chains of the made-up engine.
    private const string SampleLine = "sample: health 100, x 1, items 2, sword sword, two 2";

    // The script writes this line once LiveSplit connected to the game a 2nd time.
    private const string SecondInitLine = "update: inits 2, magic 23117";

    // The 2nd script writes this line in init {} before the timer line.
    private const string SettingsLine = "init: boss False, splits True, secret False";

    // The script writes this line in start {} after the 2nd init, so it's the last line.
    private const string StartLine = "start error: Initialize() only works in startup {}, not in start.";

    // The 3rd script writes this line through vars.Log once the string watcher of its own list read the marker.
    private const string TargetLine = "target: version 1.0, hp 1234, plain 1234, health 100, changed False, scan " + TargetMarker + ", watch "
        + TargetMarker;

    // The target keeps this text in its main module and the 3rd script scans for it.
    private const string TargetMarker = "PLUGINS-TARGET-MARKER";

    // The target process gets a name of its own, because LiveSplit finds the game by its process name.
    private const string TargetName = "PluginsTarget";

    // The 2nd script writes this line in init {} after it started and reset the timer.
    private const string TimerLine = "timer: NotRunning, Running, NotRunning";

    private static readonly TimeSpan _pollInterval = TimeSpan.FromMilliseconds(250);

    // Wait 5 minutes, because the 1st compile of a script took 27 s on a busy machine and a run compiles 3 scripts.
    private static readonly TimeSpan _timeout = TimeSpan.FromMinutes(5);

    private bool _exited;
    private string? _folder;
    private string[] _lines = [];
    private string[] _liveLines = [];
    private string[] _logLines = [];
    private string[] _targetLines = [];

    // Run LiveSplit once for all tests, because each run copies the whole LiveSplit folder.
    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        string liveSplit = LiveSplitFolder.BuildFolder();

        _folder = Path.Combine(Path.GetTempPath(), "AslHelp.Plugins.Tests", Guid.NewGuid().ToString("N"));
        string copy = Path.Combine(_folder, "LiveSplit");
        LiveSplitFolder.Copy(liveSplit, copy);
        CopyPlugin(copy);

        string resultPath = Path.Combine(_folder, "result.txt");
        string scriptPath = Path.Combine(_folder, "script.asl");
        File.WriteAllText(scriptPath, Script(resultPath));

        string liveFolder = Path.Combine(_folder, "live");
        Directory.CreateDirectory(liveFolder);
        string liveResultPath = Path.Combine(liveFolder, "result.txt");
        string liveScriptPath = Path.Combine(liveFolder, "live.asl");
        string logPath = Path.Combine(liveFolder, "live.log");
        File.WriteAllText(liveScriptPath, LiveScript(liveResultPath));
        File.WriteAllText(Path.Combine(liveFolder, "live.jsonc"), LiveOptions());

        string targetFolder = Path.Combine(_folder, "target");
        Directory.CreateDirectory(targetFolder);
        string targetPath = CompileTarget(targetFolder);
        string rootPath = Path.Combine(targetFolder, "root.txt");
        string targetScriptPath = Path.Combine(targetFolder, "target.asl");
        string targetLogPath = Path.Combine(targetFolder, "target.log");
        File.WriteAllText(targetScriptPath, TargetScript(rootPath, Path.Combine(targetFolder, "result.txt")));
        File.WriteAllText(Path.Combine(targetFolder, "target.jsonc"), TargetOptions(HashOf(targetPath)));

        string layoutPath = Path.Combine(_folder, "layout.lsl");
        File.WriteAllText(layoutPath, LiveSplitFolder.Layout(scriptPath, liveScriptPath, targetScriptPath));

        using var target = StartTarget(targetPath, rootPath);

        try
        {
            using var process = LiveSplitFolder.Start(copy, layoutPath);

            try
            {
                WaitForLastLines(process, resultPath, liveResultPath, logPath, targetLogPath);
            }
            finally
            {
                _exited = process.HasExited;
                LiveSplitFolder.Stop(process);
            }
        }
        finally
        {
            LiveSplitFolder.Stop(target);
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

    // The load line creates Plugin and the watcher reads the 2 bytes MZ of the main module of LiveSplit as 0x5A4D.
    [Test]
    public void Script_LoadsThePlugin_MapsAWatcherIntoCurrent()
    {
        Assert.That(_lines, Does.Contain("update: inits 1, magic 23117"), Describe);
    }

    // The made-up engine only uses public types of the base and of AslHelp.Engines. Its chains go through PluginBase.Watchers into current.
    [Test]
    public void Script_WatchesASampleChain_MapsItsValueIntoCurrent()
    {
        Assert.That(_lines, Does.Contain(SampleLine), Describe);
    }

    // Both forms of TryRead bind under the compiler of LiveSplit and the misspelled member returns false instead of throwing.
    [Test]
    public void Script_TriesToReadSampleChains_ReturnsTrueAndFalse()
    {
        Assert.That(_lines, Does.Contain("try read: True 100, False"), Describe);
    }

    // The plugin finds the action on the stack of the real LiveSplit.
    [Test]
    public void Script_InitializeInInit_ThrowsWithTheAction()
    {
        Assert.That(_lines, Does.Contain("init error: Initialize() only works in startup {}, not in init."), Describe);
    }

    // start {} runs inside the update of LiveSplit, so the plugin reads the name of the compiled action and not the caller.
    [Test]
    public void Script_InitializeInStart_ThrowsWithStart()
    {
        Assert.That(_lines, Does.Contain(StartLine), Describe);
    }

    // The null reaches LiveSplit on the next Update, so LiveSplit connects again and runs init {} a 2nd time.
    [Test]
    public void Script_SetsGameToNull_RunsInitAgain()
    {
        Assert.That(_lines, Does.Contain(SecondInitLine), Describe);
    }

    // The master branch of LiveSplit compiles scripts with Roslyn, which binds the anonymous object to Initialize(object) and vars.Log to the plugin.
    [Test]
    public void Script_UnderRoslyn_InitializesFromAnAnonymousObject()
    {
        Assert.That(_lines, Does.Contain("startup: vars.Log set"), Describe);
    }

    // The options file is beside the script and its log file gets the vars.Log line under the game name.
    [Test]
    public void Script_InitializesFromAnOptionsFile_LogsUnderTheGameName()
    {
        Assert.That(_logLines.Any(static line => line.Contains(LogLine, StringComparison.Ordinal)), Is.True, Describe);
    }

    // LiveSplit compiles an action with a #line directive and a PDB, so the line is the line of the call in the script file.
    [Test]
    public void Script_LogsToAFileAtTheTraceLevel_WritesTheActionAndTheLineOfTheCall()
    {
        string[] script = File.ReadAllLines(Path.Combine(_folder!, "live", "live.asl"));
        int line = Array.FindIndex(script, static text => text.Contains("vars.Log(\"startup: done\")", StringComparison.Ordinal)) + 1;

        Assert.That(_logLines.Any(text => text.EndsWith(LogLine + line + ")", StringComparison.Ordinal)), Is.True, Describe);
    }

    // The plugin rewrites the error of the script, so its log file gets the frame of the plugin instead of the frames of
    // LiveSplit and the dynamic call.
    [Test]
    public void Script_ThrowsPastThePlugin_LogsTheFramesOfThePlugin()
    {
        string error = _logLines.FirstOrDefault(static line => line.Contains(ErrorLine, StringComparison.Ordinal)) ?? "";

        using (Assert.EnterMultipleScope())
        {
            Assert.That(error, Does.Contain("Initialize() only works in startup {}, not in update."), Describe);
            Assert.That(error, Does.Contain("at AslHelp.Plugins.PluginBase.Initialize("), Describe);
            Assert.That(error, Does.Contain("at ASL line "), Describe);
            Assert.That(error, Does.Not.Contain("CallSite.Target"), Describe);
        }
    }

    // settings["boss"] reads the table row, settings["splits"] stays at the top level although the script set a
    // CurrentDefaultParent and settings["secret"] is under the parent the script added itself.
    [Test]
    public void Script_AddsSettings_ReadsThemInInit()
    {
        Assert.That(_liveLines, Does.Contain(SettingsLine), Describe);
    }

    // The timer of the plugin starts and resets the real timer.
    [Test]
    public void Script_ReadsTheTimerPhase_NotRunningThenRunning()
    {
        Assert.That(_liveLines, Does.Contain(TimerLine), Describe);
    }

    // The path watcher follows the pointer that the target wrote to root.txt and reads the 1234 behind it.
    [Test]
    public void Script_WatchesAPointerPath_LogsTheValueOfTheTarget()
    {
        Assert.That(_targetLines.Any(static line => line.Contains("hp 1234")), Is.True, Describe);
    }

    // The 3rd script keeps its own MemoryWatcherList with a pointer watcher, a chain watcher of the plugin and a watcher of LiveSplit.
    // It only calls UpdateAll(game) and reads vars.Watchers["hp"].Current, without PluginBase.Update().
    [Test]
    public void Script_WithItsOwnMemoryWatcherList_UpdatesAMixedList()
    {
        Assert.That(_targetLines.Any(static line => line.Contains("hp 1234, plain 1234, health 100, changed False")), Is.True, Describe);
    }

    // The scan finds the UTF-16 marker in the main module of the target and ReadString with ReadStringType.UTF16 reads it back.
    [Test]
    public void Script_ScansTheMainModule_ReadsTheMarkerBack()
    {
        Assert.That(_targetLines.Any(static line => line.Contains("scan " + TargetMarker)), Is.True, Describe);
    }

    // The script passes ReadStringType.AutoDetect of the LiveSplit that runs it and the watcher reads the UTF-16 marker.
    [Test]
    public void Script_WatchesAStringWithReadStringType_LogsTheString()
    {
        Assert.That(_targetLines.Any(static line => line.Contains("watch " + TargetMarker)), Is.True, Describe);
    }

    // target.jsonc has the SHA256 of the compiled target, so the plugin logs the version and the script reads it.
    [Test]
    public void Script_DetectsTheVersionByHash_SetsVersion()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_targetLines.Any(static line => line.EndsWith(TargetLine, StringComparison.Ordinal)), Is.True, Describe);
            Assert.That(_targetLines.Any(static line => line.EndsWith("[asl-help] version: 1.0", StringComparison.Ordinal)), Is.True, Describe);
        }
    }

    private string Describe()
    {
        return $"""
            LiveSplit exited: {_exited}
            result.txt:
            {string.Join("\n", _lines)}
            live/result.txt:
            {string.Join("\n", _liveLines)}
            live/live.log:
            {string.Join("\n", _logLines)}
            target/target.log:
            {string.Join("\n", _targetLines)}
            """;
    }

    private void WaitForLastLines(Process process, string resultPath, string liveResultPath, string logPath, string targetLogPath)
    {
        var clock = Stopwatch.StartNew();

        while (true)
        {
            _lines = LiveSplitFolder.ReadLines(resultPath);
            _liveLines = LiveSplitFolder.ReadLines(liveResultPath);
            _logLines = LiveSplitFolder.ReadLines(logPath);
            _targetLines = LiveSplitFolder.ReadLines(targetLogPath);

            bool done = _lines.Contains(StartLine)
                && _liveLines.Contains(TimerLine)
                && _logLines.Any(static line => line.Contains(LogLine, StringComparison.Ordinal))
                && _logLines.Any(static line => line.Contains(ErrorLine, StringComparison.Ordinal))
                && _targetLines.Any(static line => line.EndsWith(TargetLine, StringComparison.Ordinal));
            if (done || process.HasExited || clock.Elapsed > _timeout)
            {
                return;
            }

            Thread.Sleep(_pollInterval);
        }
    }

    // Compile the target with the compiler of .NET Framework, so the test doesn't need a checked-in exe.
    private static string CompileTarget(string folder)
    {
        string path = Path.Combine(folder, TargetName + ".exe");
        using CSharpCodeProvider provider = new();
        CompilerParameters parameters = new(["System.dll"], path) { GenerateExecutable = true };

        var results = provider.CompileAssemblyFromSource(parameters, TargetSource());
        Assert.That(results.Errors.HasErrors, Is.False, () => string.Join("\n", results.Errors.Cast<CompilerError>()));

        return path;
    }

    // Wait for root.txt, because the script reads it in init {} once LiveSplit finds the process.
    private static Process StartTarget(string path, string rootPath)
    {
        var target = Process.Start(new ProcessStartInfo(path, $"\"{rootPath}\"")
        {
            CreateNoWindow = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
        })!;

        if (!SpinWait.SpinUntil(() => File.Exists(rootPath), _timeout))
        {
            LiveSplitFolder.Stop(target);
            Assert.Fail($"{TargetName} didn't write {rootPath}.");
        }

        return target;
    }

    private static string HashOf(string path)
    {
        using var stream = File.OpenRead(path);
        using var sha256 = SHA256.Create();

        return string.Concat(sha256.ComputeHash(stream).Select(static part => part.ToString("x2", null)));
    }

    // Copy the test assembly as the plugin file and every assembly LiveSplit doesn't ship. Skip the assemblies in Components too,
    // because a 2nd LiveSplit.ScriptableAutoSplit next to LiveSplit.exe would give the plugin other ASL types than the script uses.
    private static void CopyPlugin(string liveSplit)
    {
        string tests = TestContext.CurrentContext.TestDirectory;
        string components = Path.Combine(liveSplit, "Components");
        File.Copy(typeof(LiveSplitTests).Assembly.Location, Path.Combine(components, "asl-help-test"));

        foreach (string file in Directory.GetFiles(tests, "*.dll"))
        {
            string name = Path.GetFileName(file);
            string target = Path.Combine(liveSplit, name);
            if (!File.Exists(target) && !File.Exists(Path.Combine(components, name)))
            {
                File.Copy(file, target);
            }
        }
    }

    // Write a line per step, because LiveSplit only logs a failed action to its own log.
    private static string Script(string resultPath)
    {
        return $$"""
            state("LiveSplit") { }

            startup
            {
                try
                {
                    vars.AslHelp = Assembly.Load(File.ReadAllBytes("Components/asl-help-test")).CreateInstance("Plugin");
                    vars.AslHelp.Initialize(new { gameName = "Magic", logLevel = "debug" });
                    vars.Log("startup: initialized");
                    File.AppendAllText(@"{{resultPath}}", "startup: vars.Log set\r\n");
                    vars.Inits = 0;
                    vars.StartChecked = false;
                }
                catch (Exception ex)
                {
                    File.AppendAllText(@"{{resultPath}}", "startup error: " + ex + "\r\n");
                }
            }

            init
            {
                vars.Inits++;

                try
                {
                    vars.AslHelp.Initialize();
                }
                catch (Exception ex)
                {
                    File.AppendAllText(@"{{resultPath}}", "init error: " + ex.Message + "\r\n");
                }

                vars.AslHelp.Watchers["magic"] = vars.AslHelp.Magic;
                var player = vars.AslHelp.Sample.GetRoot().Player;
                vars.AslHelp.Watchers["health"] = player.Health;
                vars.AslHelp.Watchers["pos"] = player.Position;
                vars.AslHelp.Watchers["items"] = player.Items.Count;
                vars.AslHelp.Watchers["sword"] = vars.AslHelp.Sample.GetGroup().Player.Items[0];
                vars.AslHelp.Watchers["two"] = player.Stats["two"];
                object health;
                int typo;
                File.AppendAllText(
                    @"{{resultPath}}",
                    "try read: " + vars.AslHelp.TryRead(out health, player.Health) + " " + health + ", "
                        + vars.AslHelp.TryRead<int>(out typo, player.Healht) + "\r\n");
                vars.AslHelp.Load();
            }

            update
            {
                vars.AslHelp.Update();
                if (vars.AslHelp.Game == null)
                {
                    return false;
                }

                vars.AslHelp.Watchers.MapTo(current);
                File.AppendAllText(@"{{resultPath}}", "update: inits " + vars.Inits + ", magic " + current.magic + "\r\n");
                File.AppendAllText(
                    @"{{resultPath}}",
                    "sample: health " + current.health + ", x " + current.pos.X + ", items " + current.items
                        + ", sword " + current.sword + ", two " + current.two + "\r\n");

                if (vars.Inits == 1)
                {
                    vars.AslHelp.Game = null;
                    return false;
                }
            }

            start
            {
                if (vars.StartChecked)
                {
                    return false;
                }

                vars.StartChecked = true;

                try
                {
                    vars.AslHelp.Initialize();
                }
                catch (Exception ex)
                {
                    File.AppendAllText(@"{{resultPath}}", "start error: " + ex.Message + "\r\n");
                }

                return false;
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

    // Initialize from the options file beside the script, add table rows under the setting of the option tree and under a
    // setting of the script and use the timer once.
    private static string LiveScript(string resultPath)
    {
        return $$"""
            state("LiveSplit") { }

            startup
            {
                try
                {
                    settings.Add("extras", false);
                    settings.CurrentDefaultParent = "extras";
                    vars.AslHelp = Assembly.Load(File.ReadAllBytes("Components/asl-help-test")).CreateInstance("Plugin");
                    vars.AslHelp.Initialize("live.jsonc");
                    vars.AslHelp.Settings.Add(new object[,]
                    {
                        { "boss", false, "Boss", "splits", "Split on the boss." },
                        { "secret", true, "Secret", "extras", null },
                    });
                    settings.CurrentDefaultParent = null;
                    vars.Log("startup: done");
                }
                catch (Exception ex)
                {
                    File.AppendAllText(@"{{resultPath}}", "startup error: " + ex + "\r\n");
                }
            }

            init
            {
                File.AppendAllText(@"{{resultPath}}", "init: boss " + settings["boss"] + ", splits " + settings["splits"] + ", secret " + settings["secret"] + "\r\n");

                string before = vars.AslHelp.Timer.Phase;
                vars.AslHelp.Timer.Start();
                string running = vars.AslHelp.Timer.Phase;
                vars.AslHelp.Timer.Reset();
                File.AppendAllText(@"{{resultPath}}", "timer: " + before + ", " + running + ", " + vars.AslHelp.Timer.Phase + "\r\n");
                vars.Thrown = false;
            }

            update
            {
                if (!vars.Thrown)
                {
                    vars.Thrown = true;
                    vars.AslHelp.Initialize();
                }
            }

            shutdown
            {
                vars.AslHelp.Shutdown();
            }
            """;
    }

    private static string LiveOptions()
    {
        return """
            {
                // The game name of the log lines.
                "gameName": "Live",
                "logFiles": [ { "path": "live.log", "logLevel": "trace" } ],
                "settings": {
                    "splits": { "label": "Splits" },
                },
            }
            """;
    }

    // Allocate a root block that points at a block with 1234 at offset 8, write the root address and wait for stdin.
    private static string TargetSource()
    {
        return $$"""
            using System;
            using System.IO;
            using System.Runtime.InteropServices;

            public static class Target
            {
                public static void Main(string[] args)
                {
                    IntPtr block = Marshal.AllocHGlobal(16);
                    Marshal.WriteInt32(block, 8, 1234);
                    IntPtr root = Marshal.AllocHGlobal(IntPtr.Size);
                    Marshal.WriteIntPtr(root, block);

                    File.WriteAllText(args[0] + ".tmp", root.ToInt64().ToString());
                    File.Move(args[0] + ".tmp", args[0]);

                    GC.KeepAlive("{{TargetMarker}}");
                    Console.ReadLine();
                }
            }
            """;
    }

    // Watch the value behind the root pointer with a MemoryWatcher of LiveSplit, scan for the marker and read the version, then log them in 1 line.
    private static string TargetScript(string rootPath, string resultPath)
    {
        string signature = string.Join(" ", Encoding.Unicode.GetBytes(TargetMarker).Select(static part => part.ToString("X2", null)));

        return $$"""
            state("{{TargetName}}") { }

            startup
            {
                try
                {
                    vars.AslHelp = Assembly.Load(File.ReadAllBytes("Components/asl-help-test")).CreateInstance("Plugin");
                    vars.AslHelp.Initialize("target.jsonc");
                    vars.Logged = false;
                }
                catch (Exception ex)
                {
                    File.AppendAllText(@"{{resultPath}}", "startup error: " + ex + "\r\n");
                }
            }

            init
            {
                try
                {
                    IntPtr root = new IntPtr(long.Parse(File.ReadAllText(@"{{rootPath}}")));
                    IntPtr marker = vars.AslHelp.Memory.Scan("{{signature}}");
                    vars.Marker = vars.AslHelp.Memory.ReadString({{TargetMarker.Length}}, ReadStringType.UTF16, marker);

                    var hp = vars.AslHelp.Watch<int>(root, 0x8);
                    hp.Name = "hp";
                    var health = vars.AslHelp.Watch(vars.AslHelp.Sample.GetRoot().Player.Health);
                    health.Name = "health";
                    var text = vars.AslHelp.WatchString({{TargetMarker.Length}}, ReadStringType.AutoDetect, marker);
                    text.Name = "marker";
                    vars.Watchers = new MemoryWatcherList
                    {
                        hp,
                        health,
                        text,
                        new MemoryWatcher<int>(new DeepPointer(root, 0x8)) { Name = "plain" },
                    };

                    vars.Version = vars.AslHelp.Version;
                }
                catch (Exception ex)
                {
                    File.AppendAllText(@"{{resultPath}}", "init error: " + ex + "\r\n");
                }
            }

            update
            {
                vars.Watchers.UpdateAll(game);

                if (!vars.Logged && vars.Watchers["marker"].Current != null)
                {
                    vars.Log(
                        "target: version " + vars.Version + ", hp " + vars.Watchers["hp"].Current + ", plain " + vars.Watchers["plain"].Current
                            + ", health " + vars.Watchers["health"].Current + ", changed " + vars.Watchers["hp"].Changed
                            + ", scan " + vars.Marker + ", watch " + vars.Watchers["marker"].Current);
                    vars.Logged = true;
                }
            }

            shutdown
            {
                vars.AslHelp.Shutdown();
            }
            """;
    }

    private static string TargetOptions(string hash)
    {
        return $$"""
            {
                "gameName": "Target",
                "logFiles": [ { "path": "target.log" } ],
                "versions": [
                    { "version": "1.0", "hash": "{{hash}}" },
                ],
            }
            """;
    }
}
