using AslHelp.Plugins.Tests;
using NUnit.Framework;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace AslHelp.Plugins.Unreal.Tests;

public sealed class UdkLiveSplitTests
{
    // The script writes this line on its 2nd update with the value of the chain watcher in its own list.
    private const string ClassicLine = "[info] [Udk] classic: intValue 1337";

    private const string PluginFile = "asl-help-unreal";

    // The script writes this line on its 1st update.
    private const string ValuesLine = "[info] [Udk] values: intValue 1337, x 1";

    private static readonly TimeSpan _pollInterval = TimeSpan.FromMilliseconds(250);

    // Wait 5 minutes, because the 1st compile of a script took 27 s on a busy machine.
    private static readonly TimeSpan _timeout = TimeSpan.FromMinutes(5);

    private bool _exited;
    private string? _folder;
    private string[] _lines = [];
    private string[] _resultLines = [];

    // Run LiveSplit once for all tests, because each run copies the whole LiveSplit folder and starts the player.
    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        string liveSplit = LiveSplitFolder.BuildFolder();
        using var player = UdkFixturePlayer.Lock();

        _folder = Path.Combine(Path.GetTempPath(), "AslHelp.Plugins.Unreal.Tests", Guid.NewGuid().ToString("N"));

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

    // A 64-bit LiveSplit reads the 32-bit server. World in UDK doesn't have reflected properties, so the script starts at a live object.
    [Test]
    public void Script_OnTheUdkPlayer_ReadsFixtureValuesThroughClassInstances()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(_lines, Has.One.EndsWith("facts: 3.7258, Profiles/unreal3-2010-08-BETA.json"), Describe);
            Assert.That(_lines, Has.One.EndsWith(ValuesLine), Describe);
        }
    }

    // The script also keeps a chain watcher in its own MemoryWatcherList and updates it with UpdateAll(game).
    [Test]
    public void Script_WithItsOwnMemoryWatcherList_WatchesChains()
    {
        Assert.That(_lines, Has.One.EndsWith(ClassicLine), Describe);
    }

    private string Describe()
    {
        return $"""
            LiveSplit exited: {_exited}
            result.txt:
            {string.Join("\n", _resultLines)}
            udk.log:
            {string.Join("\n", _lines)}
            """;
    }

    private void Run(string liveSplit, UdkFixturePlayer player, string folder)
    {
        string copy = Path.Combine(folder, "LiveSplit");
        LiveSplitFolder.Copy(liveSplit, copy);
        File.Copy(
            Path.Combine(TestContext.CurrentContext.TestDirectory, "merged", PluginFile + ".dll"),
            Path.Combine(copy, "Components", PluginFile));

        string resultPath = Path.Combine(folder, "result.txt");
        string scriptPath = Path.Combine(folder, "udk.asl");
        string logPath = Path.Combine(folder, "udk.log");
        File.WriteAllText(scriptPath, Script(resultPath));
        File.WriteAllText(Path.Combine(folder, "udk.jsonc"), """{ "gameName": "Udk", "logFiles": [ { "path": "udk.log" } ] }""");

        string layoutPath = Path.Combine(folder, "layout.lsl");
        File.WriteAllText(layoutPath, LiveSplitFolder.Layout(scriptPath));

        _ = player.Start();
        using var process = LiveSplitFolder.Start(copy, layoutPath);

        try
        {
            var clock = Stopwatch.StartNew();

            while (true)
            {
                _lines = LiveSplitFolder.ReadLines(logPath);
                _resultLines = LiveSplitFolder.ReadLines(resultPath);

                bool done = _lines.Any(static line => line.EndsWith(ValuesLine, StringComparison.Ordinal))
                && _lines.Any(static line => line.EndsWith(ClassicLine, StringComparison.Ordinal));

                if (done || process.HasExited || clock.Elapsed > _timeout)
                {
                    return;
                }

                Thread.Sleep(_pollInterval);
            }
        }
        finally
        {
            _exited = process.HasExited;
            LiveSplitFolder.Stop(process);
        }
    }

    // Write each new reason of a failed init {} to a file, because LiveSplit only logs a failed action to its own log.
    // init {} throws again, so LiveSplit runs it again until the attach works.
    private static string Script(string resultPath)
    {
        return $$"""
            state("{{UdkFixturePlayer.ProcessName}}") { }

            startup
            {
                try
                {
                    vars.AslHelp = Assembly.Load(File.ReadAllBytes("Components/{{PluginFile}}")).CreateInstance("Plugin");
                    vars.AslHelp.Initialize("udk.jsonc");
                    vars.Error = "";
                    vars.Ticks = 0;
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
                    var data = vars.AslHelp.Unreal.GetPackage("Fixture").GetClass("FixtureData").GetInstances()[0];
                    vars.AslHelp.Watchers["intValue"] = data.IntValue;
                    vars.AslHelp.Watchers["pos"] = data.Position;
                    var intValue = vars.AslHelp.Watch(data.IntValue);
                    intValue.Name = "intValue";
                    vars.Watchers = new MemoryWatcherList { intValue };
                    vars.Log("facts: " + vars.AslHelp.Unreal.EngineVersion + ", " + vars.AslHelp.Unreal.ProfileName);
                    vars.AslHelp.Load();
                }
                catch (Exception ex)
                {
                    if (ex.Message != vars.Error)
                    {
                        vars.Error = ex.Message;
                        File.AppendAllText(@"{{resultPath}}", "init error: " + ex.Message + "\r\n");
                    }

                    throw;
                }
            }

            update
            {
                vars.AslHelp.Update();
                vars.AslHelp.Watchers.MapTo(current);
                vars.Watchers.UpdateAll(game);
                vars.Ticks++;

                if (vars.Ticks == 1)
                {
                    vars.Log("values: intValue " + current.intValue + ", x " + current.pos.X);
                }

                if (vars.Ticks == 2)
                {
                    vars.Log("classic: intValue " + vars.Watchers["intValue"].Current);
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
}
