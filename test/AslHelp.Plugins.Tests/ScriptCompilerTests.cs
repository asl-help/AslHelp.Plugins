using AslHelp.Plugins.Members;
using AslHelp.Plugins.Tests.Sample;
using Microsoft.CSharp;
using Microsoft.CSharp.RuntimeBinder;
using NUnit.Framework;
using System;
using System.CodeDom.Compiler;
using System.Collections.Generic;
using System.Diagnostics;
using System.Dynamic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;

namespace AslHelp.Plugins.Tests;

// CSharpCodeProvider with compiler version v4.0 (C# 5) compiles these scripts without a LiveSplit build and calls the plugin through
// dynamic, because C# 5 is the oldest form a script can have. LiveSplitTests checks Roslyn, the compiler of LiveSplit.
public sealed class ScriptCompilerTests
{
    private NativeBlocks _blocks = new();
    private string _folder = "";
    private Process? _game;
    private FakeScriptHost _host = new();
    private FakePlugin? _plugin;
    private TraceRecorder? _trace;

    [SetUp]
    public void SetUp()
    {
        _blocks = new();
        _folder = Path.Combine(Path.GetTempPath(), "AslHelp.Plugins.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
        _game = Process.GetCurrentProcess();
        _host = new() { ScriptPath = Path.Combine(_folder, "Game.asl"), Vars = new ExpandoObject() };
        _plugin = new(_host);
        _trace = new();
    }

    [TearDown]
    public void TearDown()
    {
        _plugin?.Shutdown();
        _trace?.Dispose();
        _game?.Dispose();
        _blocks.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    // The binder picks Initialize(object) for an anonymous object and Initialize(string) for a path.
    [Test]
    public void Script_CompiledAsCSharp5_InitializesFromAnAnonymousObject()
    {
        var run = Compile("""
            public static object Run(dynamic plugin, dynamic vars)
            {
                try
                {
                    plugin.Initialize("missing.jsonc");
                }
                catch (InvalidOperationException ex)
                {
                    vars.PathError = ex.Message;
                }

                plugin.Initialize(new { gameName = "Live" });
                vars.Log("hp: 5");
                return vars.PathError;
            }
            """);

        object? pathError = run(_plugin!, _host.Vars);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(pathError, Does.Contain(Path.Combine(_folder, "missing.jsonc")));
            Assert.That(_trace!.Texts, Does.Contain("[info] [Live] hp: 5"));
        }
    }

    // Both settings forms, both log delegates, LogToFile with its defaults and the timer phase bind under C# 5.
    [Test]
    public void Script_CompiledAsCSharp5_AddsSettingsAndLogs()
    {
        var run = Compile("""
            public static object Run(dynamic plugin, dynamic vars)
            {
                plugin.Initialize();
                plugin.Settings.Add(new Dictionary<string, string> { { "splits", "Splits" } });
                plugin.Settings.Add(new object[,] { { "boss", "Boss", "splits", false, "tip" } });
                vars.Log(5);
                vars.LogFormat("hp: {0}", 6);
                plugin.LogToFile();
                return plugin.Timer.Phase;
            }
            """);

        object? phase = run(_plugin!, _host.Vars);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(phase, Is.EqualTo("NotRunning"));
            Assert.That(_host.Settings.Select(static setting => setting.Id), Is.EqualTo(["splits", "boss"]));
            Assert.That(_trace!.Texts, Is.EqualTo(["[info] [Game] 5", "[info] [Game] hp: 6"]));
            Assert.That(File.Exists(Path.Combine(_folder, "Game.log")), Is.True);
        }
    }

    // A lambda needs a delegate type to bind through dynamic, so Initialize doesn't offer a lambda form.
    [Test]
    public void Script_WithABareLambdaAsCSharp5_DoesNotCompile()
    {
        var results = CompileResults("""
            public static object Run(dynamic plugin, dynamic vars)
            {
                plugin.Initialize(o => { });
                return null;
            }
            """);

        Assert.That(results.Errors.Cast<CompilerError>().Select(static error => error.ErrorNumber), Does.Contain("CS1977"));
    }

    // The binder picks each form by the type of the 1st location argument.
    [Test]
    public void Script_CompiledAsCSharp5_WatchesAndReadsThroughEveryLocationForm()
    {
        var block = _blocks.AllocateZeroed(16);
        Marshal.WriteInt32(block, 8, 1234);
        _host.Game = _game;
        Vars["Root"] = _blocks.AllocatePointer(block).ToInt64();
        var run = Compile("""
            public static object Run(dynamic plugin, dynamic vars)
            {
                plugin.Initialize();
                IntPtr root = new IntPtr(vars.Root);
                var results = new List<object>();
                results.Add(plugin.Watch<ushort>(0).Current);
                results.Add(plugin.Watch<ushort>("kernel32.dll", 0).Current);
                results.Add(plugin.Watch<int>(root, 0x8).Current);
                results.Add(plugin.WatchString(2, 0).Current);
                results.Add(plugin.WatchArray<byte>(2, 0).Current[1]);
                results.Add(plugin.Memory.Read<ushort>(0));
                results.Add(plugin.Memory.Read<int>(root, 0x8u));
                results.Add(plugin.Memory.ReadArray<byte>(2, "kernel32.dll", 0)[0]);
                results.Add(plugin.Memory.Read<int>(plugin.Memory.Deref(root, 8)));
                results.Add(plugin.Memory.Read<int>(plugin.Memory.ReadPointer(root) + 8));
                return string.Join(",", results);
            }
            """);

        Assert.That(run(_plugin!, _host.Vars), Is.EqualTo("23117,23117,1234,MZ,90,23117,1234,77,1234,1234"));
    }

    // The optional offset and size, the module defaults, a switch on Version and WatchFile bind under C# 5.
    [Test]
    public void Script_CompiledAsCSharp5_ScansAndDetectsTheVersion()
    {
        Assume.That(Environment.Is64BitProcess, "A 32-bit test process reads the operand of ReadGlobal as an absolute address.");
        _host.Game = _game;
        Vars["Size"] = _game!.MainModule.ModuleMemorySize;
        Vars["Branch"] = _blocks.Allocate([0xE8, 0xE0, 0xFF, 0xFF, 0xFF]).ToInt64();
        var run = Compile("""
            public static object Run(dynamic plugin, dynamic vars)
            {
                plugin.Initialize(new { versions = new Dictionary<string, object> { { "1.0", new { memorySize = vars.Size } } } });
                IntPtr mz = plugin.Memory.Scan("4D 5A");
                IntPtr plusOne = plugin.Memory.Scan("4D 5A", 1);
                IntPtr operand = new IntPtr(vars.Branch) + 1;
                IntPtr branch = plugin.Memory.ReadBranch(operand);
                IntPtr global = plugin.Memory.ReadGlobal(operand);

                string name;
                switch ((string)plugin.Version)
                {
                    case "1.0":
                        name = "first";
                        break;
                    default:
                        name = "unknown";
                        break;
                }

                return (plusOne.ToInt64() - mz.ToInt64()) + "," + name + "," + plugin.GetHash().Length + ","
                    + (plugin.GetMemorySize() == vars.Size) + "," + (branch == global) + ","
                    + plugin.WatchFile("game.log").Lines.Count;
            }
            """);

        Assert.That(run(_plugin!, _host.Vars), Is.EqualTo("1,first,64,True,True,0"));
    }

    // Members, an index, a key, Count, the registry and a struct member of current bind under C# 5.
    [Test]
    public void Script_CompiledAsCSharp5_WatchesChains()
    {
        Vars["Root"] = new MemberChain(SampleObject.CreateWorld().Path);
        var run = Compile("""
            public static object Run(dynamic plugin, dynamic vars)
            {
                plugin.Initialize();
                var player = vars.Root.Player;
                plugin.Watchers["health"] = player.Health;
                plugin.Watchers["sword"] = player.Items[0];
                plugin.Watchers["two"] = player.Stats["two"];
                plugin.Watchers["items"] = player.Items.Count;
                plugin.Watchers["pos"] = player.Position;
                dynamic current = new System.Dynamic.ExpandoObject();
                plugin.Update();
                plugin.Watchers.MapTo(current);
                return current.health + "," + current.sword + "," + current.two + "," + current.items + "," + current.pos.X + "," + current.pos;
            }
            """);

        Assert.That(run(_plugin!, _host.Vars), Is.EqualTo("100,sword,2,2,1,Vector(X: 1, Y: 2, Z: 3)"));
    }

    // A ulong doesn't fit any location form, so an absolute address passed as a number fails to bind.
    [Test]
    public void Script_ReadWithAULongAddress_ThrowsABinderError()
    {
        _host.Game = _game;
        var run = Compile("""
            public static object Run(dynamic plugin, dynamic vars)
            {
                plugin.Initialize();
                return plugin.Memory.Read<int>(0x7FF000000000UL);
            }
            """);

        Assert.That(() => run(_plugin!, _host.Vars), Throws.TypeOf<RuntimeBinderException>());
    }

    private IDictionary<string, object?> Vars => _host.Vars;

    private static Func<object, object, object?> Compile(string body)
    {
        var results = CompileResults(body);
        Assert.That(results.Errors.HasErrors, Is.False, () => string.Join("\n", results.Errors.Cast<CompilerError>()));

        var run = results.CompiledAssembly.GetType("Script")!.GetMethod("Run")!;

        return (plugin, vars) =>
        {
            try
            {
                return run.Invoke(null, [plugin, vars]);
            }
            catch (TargetInvocationException ex)
            {
                throw ex.InnerException!;
            }
        };
    }

    private static CompilerResults CompileResults(string body)
    {
        using CSharpCodeProvider provider = new(new Dictionary<string, string> { ["CompilerVersion"] = "v4.0" });
        CompilerParameters parameters = new(["System.dll", "System.Core.dll", "Microsoft.CSharp.dll"]) { GenerateInMemory = true };

        string source = $$"""
            using System;
            using System.Collections.Generic;

            public static class Script
            {
            {{body}}
            }
            """;

        return provider.CompileAssemblyFromSource(parameters, source);
    }
}
