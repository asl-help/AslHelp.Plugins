using AslHelp.Memory;
using AslHelp.Memory.Remote;
using NUnit.Framework;
using System;
using System.CodeDom.Compiler;
using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace AslHelp.Plugins.Tests;

/// <summary>
///     Runs a small process with a function that a test patches and calls.
/// </summary>
/// <remarks>
///     A test can't patch a function of its own process, because a patch suspends every thread of the process.
///     The process exits when its input closes, so it doesn't outlive the test run.
/// </remarks>
internal sealed class FunctionChild : IDisposable
{
    /// <summary>
    ///     The offset of <see cref="Entry"/> in the main module, which is unused space after the headers.
    /// </summary>
    public const int EntryOffset = 0xF00;

    private readonly RemoteProcessMemory _memory;

    private FunctionChild(Process process)
    {
        Process = process;
        Entry = ReadAddress();
        ReservedEntry = ReadAddress();
        _memory = RemoteProcessMemory.Open(process).Unwrap();
    }

    /// <summary>
    ///     Gets the address of the function in the main module.
    /// </summary>
    public IntPtr Entry { get; }

    /// <summary>
    ///     Gets the process.
    /// </summary>
    public Process Process { get; }

    /// <summary>
    ///     Gets the address that <see cref="Commit"/> writes the function to. It isn't readable before that.
    /// </summary>
    public IntPtr ReservedEntry { get; }

    /// <summary>
    ///     Compiles the process with the compiler of .NET Framework.
    /// </summary>
    /// <param name="folder">The folder of the executable.</param>
    /// <param name="platform">The platform of the process, <c>x64</c> or <c>x86</c>.</param>
    /// <returns>
    ///     The full path of the executable.
    /// </returns>
    public static string Compile(string folder, string platform)
    {
        string path = Path.Combine(folder, $"FunctionChild-{platform}.exe");
        CompilerParameters parameters = new(["System.dll"], path) { CompilerOptions = "/platform:" + platform, GenerateExecutable = true };

        return TestAssembly.Compile(parameters, Source());
    }

    /// <summary>
    ///     Starts the process and waits until its function is there.
    /// </summary>
    /// <param name="path">The path that <see cref="Compile"/> returned.</param>
    /// <returns>
    ///     The process.
    /// </returns>
    public static FunctionChild Start(string path)
    {
        return new(Process.Start(new ProcessStartInfo(path)
        {
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
        })!);
    }

    /// <summary>
    ///     Calls a function in the process and waits until every call returned.
    /// </summary>
    /// <param name="function">The address of the function.</param>
    /// <param name="count">The number of calls.</param>
    public void Call(IntPtr function, int count)
    {
        Run(FormattableString.Invariant($"call {function.ToInt64()} {count}"));
    }

    /// <summary>
    ///     Makes the page of <see cref="ReservedEntry"/> readable and writes the function to it.
    /// </summary>
    public void Commit()
    {
        Run("commit");
    }

    /// <summary>
    ///     Reads as many bytes as <see cref="FunctionCode.Bytes"/> has.
    /// </summary>
    /// <param name="function">The address of the function.</param>
    /// <returns>
    ///     The bytes.
    /// </returns>
    public byte[] ReadCode(IntPtr function)
    {
        byte[] code = new byte[FunctionCode.Bytes.Length];
        _memory.Read((Address)function, code).Unwrap();

        return code;
    }

    /// <summary>
    ///     Starts 4 threads in the process that call a function until <see cref="StopCalls"/>.
    /// </summary>
    /// <param name="function">The address of the function.</param>
    public void StartCalls(IntPtr function)
    {
        Run(FormattableString.Invariant($"start {function.ToInt64()}"));
    }

    /// <summary>
    ///     Stops the threads of <see cref="StartCalls"/> and waits until every call returned.
    /// </summary>
    public void StopCalls()
    {
        Run("stop");
    }

    /// <summary>
    ///     Writes code to the process.
    /// </summary>
    /// <param name="function">The address of the function.</param>
    /// <param name="code">The code.</param>
    public void WriteCode(IntPtr function, params byte[] code)
    {
        _memory.Write((Address)function, code).Unwrap();
    }

    /// <summary>
    ///     Ends the process.
    /// </summary>
    public void Dispose()
    {
        LiveSplitFolder.Stop(Process);
        _memory.Dispose();
        Process.Dispose();
    }

    private IntPtr ReadAddress()
    {
        return new(long.Parse(Process.StandardOutput.ReadLine()!, CultureInfo.InvariantCulture));
    }

    private void Run(string command)
    {
        Process.StandardInput.WriteLine(command);
        Assert.That(Process.StandardOutput.ReadLine(), Is.EqualTo("done"), command);
    }

    // Write the function into the main module and reserve a page. Then run 1 command per line until stdin closes.
    private static string Source()
    {
        return $$"""
            using System;
            using System.Runtime.InteropServices;
            using System.Threading;

            public static class Child
            {
                private const uint Commit = 0x1000;
                private const uint ExecuteReadWrite = 0x40;
                private const uint PageSize = 0x1000;
                private const uint Reserve = 0x2000;

                private static readonly byte[] _code = { {{string.Join(", ", FunctionCode.Bytes)}} };
                private static readonly Thread[] _threads = new Thread[4];

                private static volatile bool _isCalling;

                [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
                private delegate int Function();

                public static void Main()
                {
                    uint oldProtection;
                    IntPtr module = Marshal.GetHINSTANCE(typeof(Child).Module);
                    VirtualProtect(module, new UIntPtr(PageSize), ExecuteReadWrite, out oldProtection);
                    IntPtr entry = module + {{EntryOffset}};
                    Marshal.Copy(_code, 0, entry, _code.Length);
                    IntPtr reserved = VirtualAlloc(IntPtr.Zero, new UIntPtr(PageSize), Reserve, ExecuteReadWrite);
                    Console.WriteLine(entry.ToInt64());
                    Console.WriteLine(reserved.ToInt64());

                    string line;
                    while ((line = Console.ReadLine()) != null)
                    {
                        string[] words = line.Split(' ');
                        if (words[0] == "commit")
                        {
                            VirtualAlloc(reserved, new UIntPtr(PageSize), Commit, ExecuteReadWrite);
                            Marshal.Copy(_code, 0, reserved, _code.Length);
                        }
                        else if (words[0] == "stop")
                        {
                            _isCalling = false;
                            foreach (Thread thread in _threads)
                            {
                                thread.Join();
                            }
                        }
                        else
                        {
                            IntPtr address = new IntPtr(long.Parse(words[1]));
                            Function function = (Function)Marshal.GetDelegateForFunctionPointer(address, typeof(Function));
                            if (words[0] == "start")
                            {
                                Start(function);
                            }
                            else
                            {
                                for (int i = 0; i < int.Parse(words[2]); i++)
                                {
                                    function();
                                }
                            }
                        }

                        Console.WriteLine("done");
                    }
                }

                private static void Start(Function function)
                {
                    _isCalling = true;
                    for (int i = 0; i < _threads.Length; i++)
                    {
                        _threads[i] = new Thread(() =>
                        {
                            while (_isCalling)
                            {
                                function();
                            }
                        });
                        _threads[i].IsBackground = true;
                        _threads[i].Start();
                    }
                }

                [DllImport("kernel32.dll")]
                private static extern IntPtr VirtualAlloc(IntPtr address, UIntPtr size, uint type, uint protection);

                [DllImport("kernel32.dll")]
                private static extern bool VirtualProtect(IntPtr address, UIntPtr size, uint protection, out uint oldProtection);
            }
            """;
    }
}
