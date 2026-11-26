using Microsoft.CSharp;
using NUnit.Framework;
using System;
using System.CodeDom.Compiler;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Xml.Linq;

namespace AslHelp.Plugins.Tests;

public sealed class LiveSplitTests
{
    // Set PLUGINS_LIVESPLIT to the folder of a Debug build of LiveSplit with LiveSplit.exe in it.
    private const string LiveSplitVariable = "PLUGINS_LIVESPLIT";

    // The 2nd script writes this line to its log file in startup {}.
    private const string LogLine = "[info] [Live] startup: done";

    // The script writes this line once LiveSplit connected to the game a 2nd time.
    private const string SecondInitLine = "update: inits 2, magic 23117";

    // The 2nd script writes this line in init {} before the timer line.
    private const string SettingsLine = "init: boss False, splits True, secret False";

    // The script writes this line in start {} after the 2nd init, so it's the last line.
    private const string StartLine = "start error: Initialize() only works in startup {}, not in start.";

    // The target keeps this text in its main module and the 3rd script scans for it.
    private const string TargetMarker = "PLUGINS-TARGET-MARKER";

    // The target process gets a name of its own, because LiveSplit finds the game by its process name.
    private const string TargetName = "PluginsTarget";

    // The 3rd script writes this line through vars.Log on its 1st update.
    private const string TargetLine = "target: version 1.0, hp 1234, scan " + TargetMarker;

    // The 2nd script writes this line in init {} after it started and reset the timer.
    private const string TimerLine = "timer: NotRunning, Running, NotRunning";

    private static readonly string[] _jsonAssemblies =
    [
        "Microsoft.Bcl.AsyncInterfaces",
        "System.IO.Pipelines",
        "System.Text.Encodings.Web",
        "System.Text.Json",
    ];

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
        string? liveSplit = Environment.GetEnvironmentVariable(LiveSplitVariable);
        Assume.That(
            liveSplit is not null && File.Exists(Path.Combine(liveSplit, "LiveSplit.exe")),
            $"Set {LiveSplitVariable} to the folder of a Debug build of LiveSplit to run these tests.");

        _folder = Path.Combine(Path.GetTempPath(), "AslHelp.Plugins.Tests", Guid.NewGuid().ToString("N"));
        string copy = Path.Combine(_folder, "LiveSplit");
        CopyFolder(liveSplit!, copy);
        CopyPlugin(copy);
        UpdateJsonAssemblies(copy);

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
        File.WriteAllText(layoutPath, Layout(scriptPath, liveScriptPath, targetScriptPath));

        using var target = StartTarget(targetPath, rootPath);

        try
        {
            ProcessStartInfo startInfo = new(Path.Combine(copy, "LiveSplit.exe"), $"-l \"{layoutPath}\"")
            {
                UseShellExecute = false,
                WorkingDirectory = copy,
            };
            using var process = Process.Start(startInfo)!;

            try
            {
                WaitForLastLines(process, resultPath, liveResultPath, logPath, targetLogPath);
            }
            finally
            {
                _exited = process.HasExited;
                Stop(process);
            }
        }
        finally
        {
            Stop(target);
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
        Assert.That(_logLines.Any(static line => line.EndsWith(LogLine, StringComparison.Ordinal)), Is.True, Describe);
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

    // The watcher follows the pointer that the target wrote to root.txt and reads the 1234 behind it.
    [Test]
    public void Script_WatchesAPointerPath_LogsTheValueOfTheTarget()
    {
        Assert.That(_targetLines.Any(static line => line.Contains("hp 1234")), Is.True, Describe);
    }

    // The scan finds the UTF-16 marker in the main module of the target and ReadStringUtf16 reads it back.
    [Test]
    public void Script_ScansTheMainModule_ReadsTheMarkerBack()
    {
        Assert.That(_targetLines.Any(static line => line.Contains("scan " + TargetMarker)), Is.True, Describe);
    }

    // target.jsonc has the SHA256 of the compiled target, so the plugin logs the version and the script reads it.
    [Test]
    public void Script_DetectsTheVersionByHash_SetsVersion()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_targetLines.Any(static line => line.EndsWith(TargetLine, StringComparison.Ordinal)), Is.True, Describe);
            Assert.That(_targetLines.Any(static line => line.EndsWith("[Target] version: 1.0", StringComparison.Ordinal)), Is.True, Describe);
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
            _lines = ReadLines(resultPath);
            _liveLines = ReadLines(liveResultPath);
            _logLines = ReadLines(logPath);
            _targetLines = ReadLines(targetLogPath);

            bool done = _lines.Contains(StartLine)
                && _liveLines.Contains(TimerLine)
                && _logLines.Any(static line => line.EndsWith(LogLine, StringComparison.Ordinal))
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
            Stop(target);
            Assert.Fail($"{TargetName} didn't write {rootPath}.");
        }

        return target;
    }

    // Skip the kill of a process that already exited, because Kill throws for it on .NET Framework.
    private static void Stop(Process process)
    {
        if (!process.HasExited)
        {
            process.Kill();
        }

        process.WaitForExit();
    }

    private static string HashOf(string path)
    {
        using var stream = File.OpenRead(path);
        using var sha256 = SHA256.Create();

        return string.Concat(sha256.ComputeHash(stream).Select(static part => part.ToString("x2", null)));
    }

    // Share the write, because a script or a log file appends to the file while the test reads it.
    private static string[] ReadLines(string path)
    {
        if (!File.Exists(path))
        {
            return [];
        }

        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using StreamReader reader = new(stream);

        return reader.ReadToEnd().Split(["\r\n"], StringSplitOptions.RemoveEmptyEntries);
    }

    // Copy the test assembly as the plugin file and every assembly LiveSplit doesn't ship next to LiveSplit.exe.
    private static void CopyPlugin(string liveSplit)
    {
        string tests = TestContext.CurrentContext.TestDirectory;
        File.Copy(typeof(LiveSplitTests).Assembly.Location, Path.Combine(liveSplit, "Components", "asl-help-test"));

        foreach (string file in Directory.GetFiles(tests, "*.dll"))
        {
            string target = Path.Combine(liveSplit, Path.GetFileName(file));
            if (!File.Exists(target))
            {
                File.Copy(file, target);
            }
        }
    }

    // Replace the System.Text.Json assemblies of LiveSplit with the newer ones of the tests and point the redirects at them,
    // because the plugin references a newer patch than LiveSplit ships and the redirect of LiveSplit stops at its own version.
    private static void UpdateJsonAssemblies(string liveSplit)
    {
        XNamespace binding = "urn:schemas-microsoft-com:asm.v1";
        string tests = TestContext.CurrentContext.TestDirectory;
        string configPath = Path.Combine(liveSplit, "LiveSplit.exe.config");
        var config = XDocument.Load(configPath);
        var assemblyBinding = config.Descendants(binding + "assemblyBinding").First();

        foreach (string name in _jsonAssemblies)
        {
            string target = Path.Combine(liveSplit, name + ".dll");
            File.Copy(Path.Combine(tests, name + ".dll"), target, overwrite: true);

            var assemblyName = AssemblyName.GetAssemblyName(target);
            string version = assemblyName.Version.ToString();
            string token = string.Concat(assemblyName.GetPublicKeyToken().Select(static part => part.ToString("x2", null)));

            config.Descendants(binding + "dependentAssembly")
                .Where(dependent => (string?)dependent.Element(binding + "assemblyIdentity")?.Attribute("name") == name)
                .Remove();

            assemblyBinding.Add(new XElement(
                binding + "dependentAssembly",
                new XElement(
                    binding + "assemblyIdentity",
                    new XAttribute("name", name),
                    new XAttribute("publicKeyToken", token),
                    new XAttribute("culture", "neutral")),
                new XElement(
                    binding + "bindingRedirect",
                    new XAttribute("oldVersion", "0.0.0.0-" + version),
                    new XAttribute("newVersion", version))));
        }

        config.Save(configPath);
    }

    private static void CopyFolder(string source, string target)
    {
        Directory.CreateDirectory(target);

        foreach (string file in Directory.GetFiles(source))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
        }

        foreach (string folder in Directory.GetDirectories(source))
        {
            CopyFolder(folder, Path.Combine(target, Path.GetFileName(folder)));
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
                    vars.Helper = Assembly.Load(File.ReadAllBytes("Components/asl-help-test")).CreateInstance("Plugin");
                    vars.Helper.Initialize(new { gameName = "Magic", logLevel = "debug" });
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
                    vars.Helper.Initialize();
                }
                catch (Exception ex)
                {
                    File.AppendAllText(@"{{resultPath}}", "init error: " + ex.Message + "\r\n");
                }

                vars.Helper.Watchers["magic"] = vars.Helper.Magic;
                vars.Helper.Load();
            }

            update
            {
                vars.Helper.Update();
                if (vars.Helper.Game == null)
                {
                    return false;
                }

                vars.Helper.Watchers.MapTo(current);
                File.AppendAllText(@"{{resultPath}}", "update: inits " + vars.Inits + ", magic " + current.magic + "\r\n");

                if (vars.Inits == 1)
                {
                    vars.Helper.Game = null;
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
                    vars.Helper.Initialize();
                }
                catch (Exception ex)
                {
                    File.AppendAllText(@"{{resultPath}}", "start error: " + ex.Message + "\r\n");
                }

                return false;
            }

            exit
            {
                vars.Helper.Exit();
            }

            shutdown
            {
                vars.Helper.Shutdown();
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
                    vars.Helper = Assembly.Load(File.ReadAllBytes("Components/asl-help-test")).CreateInstance("Plugin");
                    vars.Helper.Initialize("live.jsonc");
                    vars.Helper.Settings.Add(new object[,]
                    {
                        { "boss", "Boss", "splits", false, "Split on the boss." },
                        { "secret", "Secret", "extras", true, null },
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

                string before = vars.Helper.Timer.Phase;
                vars.Helper.Timer.Start();
                string running = vars.Helper.Timer.Phase;
                vars.Helper.Timer.Reset();
                File.AppendAllText(@"{{resultPath}}", "timer: " + before + ", " + running + ", " + vars.Helper.Timer.Phase + "\r\n");
            }

            shutdown
            {
                vars.Helper.Shutdown();
            }
            """;
    }

    private static string LiveOptions()
    {
        return """
            {
                // The game name of the log lines.
                "gameName": "Live",
                "logFiles": [ { "path": "live.log" } ],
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

    // Watch the value behind the root pointer, scan for the marker and read the version, then log all 3 in 1 line.
    private static string TargetScript(string rootPath, string resultPath)
    {
        string signature = string.Join(" ", Encoding.Unicode.GetBytes(TargetMarker).Select(static part => part.ToString("X2", null)));

        return $$"""
            state("{{TargetName}}") { }

            startup
            {
                try
                {
                    vars.Helper = Assembly.Load(File.ReadAllBytes("Components/asl-help-test")).CreateInstance("Plugin");
                    vars.Helper.Initialize("target.jsonc");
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
                    long root = long.Parse(File.ReadAllText(@"{{rootPath}}"));
                    vars.Helper.Watchers["hp"] = vars.Helper.Watch<int>(new IntPtr(root), 0x8);
                    IntPtr marker = vars.Helper.Memory.Scan("{{signature}}");
                    vars.Marker = vars.Helper.Memory.ReadStringUtf16({{TargetMarker.Length}}, marker);
                    vars.Version = vars.Helper.Version;
                    vars.Helper.Load();
                }
                catch (Exception ex)
                {
                    File.AppendAllText(@"{{resultPath}}", "init error: " + ex + "\r\n");
                }
            }

            update
            {
                vars.Helper.Update();
                vars.Helper.Watchers.MapTo(current);

                if (!vars.Logged)
                {
                    vars.Log("target: version " + vars.Version + ", hp " + current.hp + ", scan " + vars.Marker);
                    vars.Logged = true;
                }
            }

            shutdown
            {
                vars.Helper.Shutdown();
            }
            """;
    }

    private static string TargetOptions(string hash)
    {
        return $$"""
            {
                "gameName": "Target",
                "logFiles": [ { "path": "target.log" } ],
                "versions": {
                    "1.0": { "hash": "{{hash}}" },
                },
            }
            """;
    }

    private static string Layout(string scriptPath, string liveScriptPath, string targetScriptPath)
    {
        return $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <Layout version="1.6.1">
              <Mode>Vertical</Mode>
              <X>100</X>
              <Y>100</Y>
              <VerticalWidth>300</VerticalWidth>
              <VerticalHeight>200</VerticalHeight>
              <HorizontalWidth>-1</HorizontalWidth>
              <HorizontalHeight>-1</HorizontalHeight>
              <Settings />
              <Components>
                {Component(scriptPath)}
                {Component(liveScriptPath)}
                {Component(targetScriptPath)}
              </Components>
            </Layout>
            """;
    }

    private static string Component(string scriptPath)
    {
        return $"""
            <Component>
              <Path>LiveSplit.ScriptableAutoSplit.dll</Path>
              <Settings>
                <Version>1.5</Version>
                <ScriptPath>{SecurityElement.Escape(scriptPath)}</ScriptPath>
                <Start>True</Start>
                <Reset>True</Reset>
                <Split>True</Split>
                <CustomSettings />
              </Settings>
            </Component>
            """;
    }
}
