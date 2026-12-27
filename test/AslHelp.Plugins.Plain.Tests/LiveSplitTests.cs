using AslHelp.Plugins.Tests;
using NUnit.Framework;
using NUnit.Framework.Constraints;
using System;
using System.CodeDom.Compiler;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace AslHelp.Plugins.Plain.Tests;

public sealed class LiveSplitTests
{
    private const string PluginFile = "asl-help-plain";

    // The target process gets a name of its own, because LiveSplit finds the game by its process name.
    private const string TargetName = "PluginsTarget";

    // The target counts up from this value, so a read of 0 doesn't pass for the value.
    private const int TargetStart = 1000;

    private static readonly TimeSpan _pollInterval = TimeSpan.FromMilliseconds(250);

    // Wait 5 minutes, because the 1st compile of a script took 27 s on a busy machine.
    private static readonly TimeSpan _timeout = TimeSpan.FromMinutes(5);

    // The script writes this line once the watcher saw the target call its function.
    private static readonly Regex _callsLine = new(@"\d\] \[Plain\] calls: (\d+) -> (\d+)$");

    // The script writes this line once the watcher saw the counter of the target change.
    private static readonly Regex _counterLine = new(@"\d\] \[Plain\] counter: (\d+) -> (\d+)$");

    // The script writes this line once the array watcher saw the counter of the target change.
    private static readonly Regex _valuesLine = new(@"\d\] \[Plain\] values: (\d+) -> (\d+)$");

    private bool _exited;
    private string? _folder;
    private string[] _lines = [];
    private string[] _resultLines = [];

    // Run LiveSplit once for all tests, because each run copies the whole LiveSplit folder.
    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        string liveSplit = LiveSplitFolder.BuildFolder();

        _folder = Path.Combine(Path.GetTempPath(), "AslHelp.Plugins.Plain.Tests", Guid.NewGuid().ToString("N"));
        string copy = Path.Combine(_folder, "LiveSplit");
        LiveSplitFolder.Copy(liveSplit, copy);
        CopyPlugin(Path.Combine(copy, "Components"));

        // Compile the target with the compiler of .NET Framework, so the test doesn't need a checked-in exe.
        CompilerParameters targetParameters = new(["System.dll"], Path.Combine(_folder, TargetName + ".exe")) { GenerateExecutable = true };
        string targetPath = TestAssembly.Compile(targetParameters, TargetSource());

        string rootPath = Path.Combine(_folder, "root.txt");
        string resultPath = Path.Combine(_folder, "result.txt");
        string scriptPath = Path.Combine(_folder, "plain.asl");
        string logPath = Path.Combine(_folder, "plain.log");
        File.WriteAllText(scriptPath, Script(rootPath, resultPath));
        File.WriteAllText(Path.Combine(_folder, "plain.jsonc"), Options());

        string layoutPath = Path.Combine(_folder, "layout.lsl");
        File.WriteAllText(layoutPath, LiveSplitFolder.Layout(scriptPath));

        using var target = StartTarget(targetPath, rootPath);

        try
        {
            using var process = LiveSplitFolder.Start(copy, layoutPath);

            try
            {
                WaitForLines(process, logPath, resultPath);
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

    // The plugin without an engine loads from bytes, attaches to the target and its watcher sees the counter go up.
    [Test]
    public void Script_WatchesAValueOfTheTarget_LogsItsChange()
    {
        AssertCountsUp(_counterLine, Is.GreaterThanOrEqualTo(TargetStart));
    }

    // The script reads Old[0] and Current[0] of an array watcher of the merged plugin through dynamic and sees the counter go up.
    [Test]
    public void Script_WatchesAnArrayOfTheTarget_LogsItsChange()
    {
        AssertCountsUp(_valuesLine, Is.GreaterThanOrEqualTo(TargetStart));
    }

    // The merged plugin patches the target from inside LiveSplit and the count of its function goes up from 0. It goes up from 1 when
    // the target calls the function between the patch and the 1st read.
    [Test]
    public void Script_WatchesTheCallsOfAFunction_LogsTheirCount()
    {
        AssertCountsUp(_callsLine, Is.LessThanOrEqualTo(1));
    }

    private void AssertCountsUp(Regex changeLine, IResolveConstraint start)
    {
        var match = _lines.Select(line => changeLine.Match(line)).FirstOrDefault(static match => match.Success);

        Assert.That(match, Is.Not.Null, Describe);

        int old = int.Parse(match!.Groups[1].Value, null);
        int current = int.Parse(match.Groups[2].Value, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(old, start, Describe);
            Assert.That(current, Is.GreaterThan(old), Describe);
        }
    }

    private string Describe()
    {
        return $"""
            LiveSplit exited: {_exited}
            result.txt:
            {string.Join("\n", _resultLines)}
            plain.log:
            {string.Join("\n", _lines)}
            """;
    }

    private void WaitForLines(Process process, string logPath, string resultPath)
    {
        var clock = Stopwatch.StartNew();

        while (true)
        {
            _lines = LiveSplitFolder.ReadLines(logPath);
            _resultLines = LiveSplitFolder.ReadLines(resultPath);

            bool done = new[] { _callsLine, _counterLine, _valuesLine }.All(regex => _lines.Any(regex.IsMatch));
            if (done || process.HasExited || clock.Elapsed > _timeout)
            {
                return;
            }

            Thread.Sleep(_pollInterval);
        }
    }

    // Copy the merged file without an extension, like a user does.
    private static void CopyPlugin(string components)
    {
        string merged = Path.Combine(TestContext.CurrentContext.TestDirectory, "merged", PluginFile + ".dll");

        File.Copy(merged, Path.Combine(components, PluginFile));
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

    // Allocate a counter and a function and write their addresses. Count up and call the function every 100 ms until stdin closes.
    private static string TargetSource()
    {
        return $$"""
            using System;
            using System.IO;
            using System.Runtime.InteropServices;
            using System.Threading;

            public static class Target
            {
                private const uint CommitAndReserve = 0x3000;
                private const uint ExecuteReadWrite = 0x40;

                private static readonly byte[] _code = { {{string.Join(", ", FunctionCode.Bytes)}} };

                [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
                private delegate int Function();

                public static void Main(string[] args)
                {
                    IntPtr counter = Marshal.AllocHGlobal(4);
                    Marshal.WriteInt32(counter, {{TargetStart}});

                    IntPtr entry = VirtualAlloc(IntPtr.Zero, new UIntPtr((uint)_code.Length), CommitAndReserve, ExecuteReadWrite);
                    Marshal.Copy(_code, 0, entry, _code.Length);
                    Function function = (Function)Marshal.GetDelegateForFunctionPointer(entry, typeof(Function));

                    File.WriteAllLines(args[0] + ".tmp", new[] { counter.ToInt64().ToString(), entry.ToInt64().ToString() });
                    File.Move(args[0] + ".tmp", args[0]);

                    Thread thread = new Thread(() =>
                    {
                        while (true)
                        {
                            Thread.Sleep(100);
                            Marshal.WriteInt32(counter, Marshal.ReadInt32(counter) + 1);
                            function();
                        }
                    });
                    thread.IsBackground = true;
                    thread.Start();

                    Console.ReadLine();
                }

                [DllImport("kernel32.dll")]
                private static extern IntPtr VirtualAlloc(IntPtr address, UIntPtr size, uint type, uint protection);
            }
            """;
    }

    // Write startup and init errors to a file, because LiveSplit only logs a failed action to its own log.
    private static string Script(string rootPath, string resultPath)
    {
        return $$"""
            state("{{TargetName}}") { }

            startup
            {
                try
                {
                    vars.AslHelp = Assembly.Load(File.ReadAllBytes("Components/{{PluginFile}}")).CreateInstance("Plugin");
                    vars.AslHelp.Initialize("plain.jsonc");
                    vars.CallsLogged = false;
                    vars.CounterLogged = false;
                    vars.ValuesLogged = false;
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
                    string[] addresses = File.ReadAllLines(@"{{rootPath}}");
                    IntPtr counter = new IntPtr(long.Parse(addresses[0]));
                    IntPtr function = new IntPtr(long.Parse(addresses[1]));
                    vars.AslHelp.Watchers["calls"] = vars.AslHelp.GetFunction(function).Calls;
                    vars.AslHelp.Watchers["counter"] = vars.AslHelp.Watch<int>(counter);
                    vars.AslHelp.Watchers["values"] = vars.AslHelp.WatchArray<int>(1, counter);
                }
                catch (Exception ex)
                {
                    File.AppendAllText(@"{{resultPath}}", "init error: " + ex + "\r\n");
                }
            }

            update
            {
                vars.AslHelp.Update();
                var calls = vars.AslHelp.Watchers["calls"];
                var counter = vars.AslHelp.Watchers["counter"];
                var values = vars.AslHelp.Watchers["values"];

                if (!vars.CallsLogged && calls.Changed)
                {
                    vars.Log("calls: " + calls.Old + " -> " + calls.Current);
                    vars.CallsLogged = true;
                }

                if (!vars.CounterLogged && counter.Changed && counter.Old != 0)
                {
                    vars.Log("counter: " + counter.Old + " -> " + counter.Current);
                    vars.CounterLogged = true;
                }

                if (!vars.ValuesLogged && values.Changed && values.Old != null)
                {
                    vars.Log("values: " + values.Old[0] + " -> " + values.Current[0]);
                    vars.ValuesLogged = true;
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

    private static string Options()
    {
        return """
            {
                "gameName": "Plain",
                "logFiles": [ { "path": "plain.log" } ],
            }
            """;
    }
}
