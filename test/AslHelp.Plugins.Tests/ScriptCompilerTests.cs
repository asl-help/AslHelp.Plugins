using AslHelp.Plugins.Members;
using AslHelp.Plugins.Tests.Sample;
using LiveSplit.ComponentUtil;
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
using System.Text;

namespace AslHelp.Plugins.Tests;

// CSharpCodeProvider with compiler version v4.0 (C# 5) compiles these scripts outside of LiveSplit and calls the plugin through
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

    // The binder picks each form by the type of the location, a DeepPointer of LiveSplit or an IntPtr, also before the ReadStringType of
    // LiveSplit. Each watcher is a LiveSplit watcher, so its typed Current works after a cast.
    [Test]
    public void Script_CompiledAsCSharp5_WatchesAndReadsThroughEveryLocationForm()
    {
        var block = _blocks.AllocateZeroed(16);
        Marshal.WriteInt32(block, 8, 1234);
        _host.Game = _game;
        Vars["Root"] = _blocks.AllocatePointer(block).ToInt64();
        Vars["Value"] = (block + 8).ToInt64();
        Vars["Text"] = _blocks.Allocate(Encoding.Unicode.GetBytes("hp")).ToInt64();
        var run = Compile("""
            public static object Run(dynamic plugin, dynamic vars)
            {
                plugin.Initialize();
                IntPtr root = new IntPtr(vars.Root);
                IntPtr value = new IntPtr(vars.Value);
                IntPtr text = new IntPtr(vars.Text);
                var watchers = new MemoryWatcherList
                {
                    plugin.Watch<ushort>(new DeepPointer(0)),
                    plugin.Watch<ushort>(new DeepPointer("kernel32.dll", 0)),
                    plugin.Watch<int>(new DeepPointer(root, 0x8)),
                    plugin.Watch<int>(value),
                    plugin.WatchString(new DeepPointer(0), ReadStringType.ASCII, 2),
                    plugin.WatchString(text, ReadStringType.UTF16, 2),
                    plugin.WatchArray<byte>(new DeepPointer(0), 2),
                    plugin.WatchArray<byte>(text, 2),
                };
                watchers.UpdateAll(plugin.Game);

                var results = new List<object>();
                foreach (MemoryWatcher watcher in watchers)
                {
                    results.Add(watcher.Current is byte[] ? ((byte[])watcher.Current)[1] : watcher.Current);
                }

                results.Add(((MemoryWatcher<int>)watchers[2]).Current);
                results.Add(plugin.Memory.ReadString(new DeepPointer("kernel32.dll", 0), ReadStringType.UTF8, 2));
                results.Add(plugin.Memory.ReadString(text, ReadStringType.AutoDetect, 2));
                results.Add(plugin.Memory.Read<ushort>(new DeepPointer(0)));
                results.Add(plugin.Memory.Read<int>(new DeepPointer(root, 0x8)));
                results.Add(plugin.Memory.ReadArray<byte>(new DeepPointer("kernel32.dll", 0), 2)[0]);
                results.Add(plugin.Memory.Read<int>(plugin.Memory.ReadPointer(root) + 8));
                results.Add(plugin.Memory.Read<int>(plugin.Memory.ReadPointer(new DeepPointer(root)) + 8));
                return string.Join(",", results);
            }
            """);

        Assert.That(run(_plugin!, _host.Vars), Is.EqualTo("23117,23117,1234,1234,MZ,hp,90,0,1234,MZ,hp,23117,1234,77,1234,1234"));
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

    // Members, an index, a key, Count, the list of the plugin, a struct member of current and the one-off reads bind under C# 5.
    [Test]
    public void Script_CompiledAsCSharp5_WatchesChains()
    {
        _host.Game = _game;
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
                int health = plugin.Read<int>(player.Health);
                return current.health + "," + current.sword + "," + current.two + "," + current.items + "," + current.pos.X + "," + current.pos
                    + "," + health + "," + plugin.Read(player.Position).Y;
            }
            """);

        Assert.That(run(_plugin!, _host.Vars), Is.EqualTo("100,sword,2,2,1,Vector(X: 1, Y: 2, Z: 3),100,2"));
    }

    // A script list takes a chain watcher of the plugin, a pointer watcher of the plugin and a watcher of LiveSplit. The name finds
    // each, OnChanged binds on the cast and Helper.Watchers takes a LiveSplit watcher too.
    [Test]
    public void Script_CompiledAsCSharp5_MixesPluginAndLiveSplitWatchersInOneList()
    {
        var world = SampleObject.CreateWorld();
        var block = _blocks.Allocate(BitConverter.GetBytes(5));
        _host.Game = _game;
        Vars["Root"] = new MemberChain(world.Path);
        Vars["Block"] = block.ToInt64();
        var run = Compile("""
            public static object Run(dynamic plugin, dynamic vars)
            {
                plugin.Initialize();
                IntPtr block = new IntPtr(vars.Block);
                var health = plugin.Watch(vars.Root.Player.Health);
                health.Name = "health";
                var lives = plugin.Watch<int>(new DeepPointer(block));
                lives.Name = "lives";
                vars.Changes = 0;
                ((MemoryWatcher<int>)lives).OnChanged += (MemoryWatcher<int>.DataChangedEventHandler)((old, current) => vars.Changes++);
                vars.Watchers = new MemoryWatcherList { health, lives, new MemoryWatcher<int>(block) { Name = "plain" } };
                plugin.Watchers["mp"] = new MemoryWatcher<int>(block);
                vars.Watchers.UpdateAll(plugin.Game);
                Marshal.WriteInt32(block, 6);
                vars.Watchers.UpdateAll(plugin.Game);
                plugin.Update();
                return vars.Watchers["health"].Current + "," + vars.Watchers["lives"].Current + "," + vars.Watchers["lives"].Old + ","
                    + vars.Watchers["plain"].Current + "," + vars.Changes + "," + plugin.Watchers["mp"].Current;
            }
            """);

        Assert.That(run(_plugin!, _host.Vars), Is.EqualTo("100,6,5,6,1,6"));
    }

    // A number isn't a location, so an address passed as a number fails to bind instead of reading somewhere else.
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
        CompilerParameters parameters = new(["System.dll", "System.Core.dll", "Microsoft.CSharp.dll", typeof(ReadStringType).Assembly.Location])
        {
            GenerateInMemory = true,
        };

        string source = $$"""
            using LiveSplit.ComponentUtil;
            using System;
            using System.Collections.Generic;
            using System.Runtime.InteropServices;

            public static class Script
            {
            {{body}}
            }
            """;

        return provider.CompileAssemblyFromSource(parameters, source);
    }
}
