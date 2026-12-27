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

    private IDictionary<string, object?> Vars => _host.Vars;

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
            Assert.That(_trace!.Texts, Does.Contain("[Live] hp: 5"));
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
                plugin.Settings.Add(new object[,] { { "boss", false, "Boss", "splits", "tip" } });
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
            Assert.That(_trace!.Texts, Is.EqualTo(["[Game] 5", "[Game] hp: 6"]));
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

    // The binder picks each form by the type of the start: a number for the main module, a module name, a module or an IntPtr, also
    // after a length and the ReadStringType of LiveSplit. Each watcher is a LiveSplit watcher, so its typed Current works after a cast.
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
                    plugin.Watch<ushort>(0),
                    plugin.Watch<ushort>("kernel32.dll", 0),
                    plugin.Watch<int>(root, 0x8),
                    plugin.Watch<int>(value),
                    plugin.WatchString(2, ReadStringType.ASCII, 0),
                    plugin.WatchString(2, ReadStringType.UTF16, text),
                    plugin.WatchArray<byte>(2, plugin.Memory.MainModule, 0),
                    plugin.WatchArray<byte>(2, text),
                };
                watchers.UpdateAll(plugin.Game);

                var results = new List<object>();
                foreach (MemoryWatcher watcher in watchers)
                {
                    results.Add(watcher.Current is byte[] ? ((byte[])watcher.Current)[1] : watcher.Current);
                }

                results.Add(((MemoryWatcher<int>)watchers[2]).Current);
                results.Add(plugin.Memory.ReadString(2, ReadStringType.UTF8, "kernel32.dll", 0));
                results.Add(plugin.Memory.ReadString(2, ReadStringType.AutoDetect, text));
                results.Add(plugin.Memory.Read<ushort>(0));
                results.Add(plugin.Memory.Read<int>(root, 0x8));
                results.Add(plugin.Memory.ReadArray<byte>(2, "kernel32.dll", 0)[0]);
                results.Add(plugin.Memory.Read<int>(plugin.Memory.ReadPointer(root) + 8));
                results.Add(plugin.Memory.Read<int>(plugin.Memory.Deref(root, 0x8)));
                plugin.Memory.Write(1, root, 0x8);
                plugin.Memory.Write<int>(4321, root, 0x8);
                results.Add(plugin.Memory.Read<int>(root, 0x8));
                plugin.Memory.Write<int>(1, value);
                plugin.Memory.Write(5678, value);
                results.Add(plugin.Memory.Read<int>(value));
                plugin.Memory.WriteArray(new byte[] { 9, 9 }, root, 0x8);
                plugin.Memory.WriteArray<byte>(new byte[] { 1, 2 }, root, 0x8);
                plugin.Memory.WriteArray<short>(new short[] { 9 }, value + 4);
                plugin.Memory.WriteArray(new short[] { 3 }, value + 4);
                results.Add(plugin.Memory.ReadArray<byte>(2, root, 0x8)[1] + plugin.Memory.Read<short>(value + 4));
                results.Add(plugin.Memory.Read<ushort>(plugin.Memory.MainModule, 0));
                return string.Join(",", results);
            }
            """);

        Assert.That(run(_plugin!, _host.Vars), Is.EqualTo("23117,23117,1234,1234,MZ,hp,90,0,1234,MZ,hp,23117,1234,77,1234,1234,4321,5678,5,23117"));
    }

    // The binder picks each form of GetFunction by the type of the start. The script doesn't update the watchers, because the game is
    // the test process and a patch suspends its threads.
    [Test]
    public void Script_CompiledAsCSharp5_GetsFunctionsThroughEveryLocationForm()
    {
        _host.Game = _game;
        var run = Compile("""
            public static object Run(dynamic plugin, dynamic vars)
            {
                plugin.Initialize();
                plugin.Watchers["saves"] = plugin.GetFunction(0x10).Calls;
                MemoryWatcher<long> calls = plugin.GetFunction("kernel32.dll", 0x10).Calls;
                return string.Join(",", new object[]
                {
                    plugin.GetFunction(0x10),
                    plugin.GetFunction("kernel32.dll", 0x1234),
                    plugin.GetFunction(plugin.Memory.MainModule, 0x80000000),
                    plugin.GetFunction(new IntPtr(0x7FF61234)),
                    calls.Current == plugin.Watchers["saves"].Current,
                });
            }
            """);

        string module = _game!.MainModule.ModuleName;

        Assert.That(
            run(_plugin!, _host.Vars),
            Is.EqualTo($"{module}+0x10,kernel32.dll+0x1234,{module}+0x80000000,0x7FF61234,True").IgnoreCase);
    }

    // The binder reads Current and Old of an array watcher as arrays for every location form, also while they are null.
    [Test]
    public void Script_CompiledAsCSharp5_ReadsArrayWatchersOfEveryLocationForm()
    {
        _host.Game = _game;
        Vars["Block"] = _blocks.Allocate("MZ"u8.ToArray()).ToInt64();
        var run = Compile("""
            public static object Run(dynamic plugin, dynamic vars)
            {
                plugin.Initialize();
                var watchers = new List<object>
                {
                    plugin.WatchArray<byte>(2, 0),
                    plugin.WatchArray<byte>(2, "kernel32.dll", 0),
                    plugin.WatchArray<byte>(2, plugin.Memory.MainModule, 0),
                    plugin.WatchArray<byte>(2, new IntPtr(vars.Block)),
                };

                var results = new List<object>();
                foreach (dynamic watcher in watchers)
                {
                    results.Add(watcher.Current == null);
                    watcher.Update(plugin.Game);
                    results.Add(watcher.Old == null);
                    watcher.Update(plugin.Game);
                    results.Add(watcher.Current.Length + watcher.Current[0] + watcher.Old[1]);
                }

                return string.Join(",", results);
            }
            """);

        // The length 2 and the bytes of MZ, 77 and 90, add up to 169.
        Assert.That(run(_plugin!, _host.Vars), Is.EqualTo("True,True,169,True,True,169,True,True,169,True,True,169"));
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
                plugin.Initialize(new { versions = new object[] { new { version = "1.0", memorySize = vars.Size } } });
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

                IntPtr block = new IntPtr(vars.Branch);
                IntPtr scannedBranch = plugin.Memory.ScanBranch(block, 5, "E8 ?? ?? ?? ??", 1);
                IntPtr scannedGlobal = plugin.Memory.ScanGlobal(block, 5, "E8", 1, 0);
                IntPtr tried;
                bool found = plugin.Memory.TryScanBranch(out tried, block, 5, "E8", 1);
                int count = 0;
                foreach (IntPtr match in plugin.Memory.ScanAll(block, 5, "?? FF"))
                {
                    count++;
                }

                var list = new List<IntPtr>(plugin.Memory.ScanAll(block, 5, "?? FF"));
                count += list.Count;

                return (plusOne.ToInt64() - mz.ToInt64()) + "," + name + "," + plugin.GetHash().Length + ","
                    + (plugin.GetMemorySize() == vars.Size) + "," + (branch == global) + ","
                    + plugin.WatchFile("game.log").Lines.Count + "," + (scannedBranch == branch) + "," + (scannedGlobal == global) + ","
                    + (found && tried == branch) + "," + count;
            }
            """);

        Assert.That(run(_plugin!, _host.Vars), Is.EqualTo("1,first,64,True,True,0,True,True,True,6"));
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
    // each, OnChanged binds on the cast and PluginBase.Watchers takes a LiveSplit watcher too.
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
                var lives = plugin.Watch<int>(block);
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

    // The Try methods take an out variable of the script through dynamic, so a script probes a path without a try block.
    [Test]
    public void Script_CompiledAsCSharp5_ProbesWithTheTryMethods()
    {
        var block = _blocks.Allocate(BitConverter.GetBytes(1234));
        _host.Game = _game;
        Vars["Block"] = block.ToInt64();
        var run = Compile("""
            public static object Run(dynamic plugin, dynamic vars)
            {
                plugin.Initialize();
                IntPtr block = new IntPtr(vars.Block);
                int hp;
                bool read = plugin.Memory.TryRead<int>(out hp, block);
                int missing;
                bool failed = plugin.Memory.TryRead<int>(out missing, "missing.dll", 0x10);
                IntPtr mz;
                bool scanned = plugin.Memory.TryScan(out mz, "4D 5A");
                bool wrote = plugin.Memory.TryWrite(5678, block);
                string text;
                bool readString = plugin.Memory.TryReadString(out text, 2, ReadStringType.ASCII, 0);
                IntPtr inModule;
                bool scannedModule = plugin.Memory.TryScan(out inModule, plugin.Memory.MainModule.Name, "4D 5A");
                int[] values;
                bool readArray = plugin.Memory.TryReadArray<int>(out values, 1, block);
                return read + "," + hp + "," + failed + "," + missing + "," + scanned + "," + (mz == plugin.Memory.MainModule.Base) + ","
                    + wrote + "," + plugin.Memory.Read<int>(block) + "," + readString + "," + text + "," + scannedModule + ","
                    + (inModule == mz) + "," + readArray + "," + values[0];
            }
            """);

        Assert.That(run(_plugin!, _host.Vars), Is.EqualTo("True,1234,False,0,True,True,True,5678,True,MZ,True,True,True,5678"));
    }

    // The binder picks the untyped TryRead for an object variable and TryRead<int> for an int variable, with or without the type argument.
    [Test]
    public void Script_CompiledAsCSharp5_ProbesChainsWithTryRead()
    {
        _host.Game = _game;
        Vars["Root"] = new MemberChain(SampleObject.CreateWorld().Path);
        var run = Compile("""
            public static object Run(dynamic plugin, dynamic vars)
            {
                plugin.Initialize();
                var player = vars.Root.Player;
                object position;
                bool read = plugin.TryRead(out position, player.Position);
                int health;
                bool readTyped = plugin.TryRead<int>(out health, player.Health);
                object typo;
                bool failed = plugin.TryRead(out typo, player.Healht);
                int inferred;
                bool readInferred = plugin.TryRead(out inferred, player.Health);
                return read + "," + ((dynamic)position).Y + "," + readTyped + "," + health + "," + failed + "," + (typo == null)
                    + "," + readInferred + "," + inferred;
            }
            """);

        Assert.That(run(_plugin!, _host.Vars), Is.EqualTo("True,2,True,100,False,True,True,100"));
    }

    // A script indexes Modules by name and enumerates it through dynamic.
    [Test]
    public void Script_CompiledAsCSharp5_ListsModules()
    {
        _host.Game = _game;
        var run = Compile("""
            public static object Run(dynamic plugin, dynamic vars)
            {
                plugin.Initialize();
                var kernel32 = plugin.Memory.Modules["KERNEL32.DLL"];
                int count = 0;
                foreach (var module in plugin.Memory.Modules)
                {
                    count++;
                }

                return (kernel32.Base == plugin.Memory.Modules["kernel32.dll"].Base) + ","
                    + plugin.Memory.Modules.ContainsKey("kernel32.dll") + "," + plugin.Memory.Modules.ContainsKey("missing.dll") + ","
                    + (count > 1) + "," + (plugin.Memory.PointerSize == IntPtr.Size);
            }
            """);

        Assert.That(run(_plugin!, _host.Vars), Is.EqualTo("True,True,False,True,True"));
    }

    // A literal over int.MaxValue is a uint, which converts to the long offset into the main module. The read past the end of the
    // module fails, so the call bound.
    [Test]
    public void Script_ReadWithAUintOffset_BindsToTheMainModule()
    {
        _host.Game = _game;
        var run = Compile("""
            public static object Run(dynamic plugin, dynamic vars)
            {
                plugin.Initialize();
                try
                {
                    plugin.Memory.Read<byte>(0x80000000);
                    return "read";
                }
                catch (InvalidOperationException)
                {
                    return "bound";
                }
            }
            """);

        Assert.That(run(_plugin!, _host.Vars), Is.EqualTo("bound"));
    }

    // A ulong converts to neither the long offset into the main module nor an IntPtr, so it fails to bind instead of reading somewhere else.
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
