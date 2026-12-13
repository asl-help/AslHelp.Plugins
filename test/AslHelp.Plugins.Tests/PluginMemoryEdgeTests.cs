using LiveSplit.ComponentUtil;
using NUnit.Framework;
using System;
using System.Diagnostics;
using System.Linq;

namespace AslHelp.Plugins.Tests;

// Call the memory surface with arguments at the edges of the address space and after the game process changed.
public sealed class PluginMemoryEdgeTests
{
    private static readonly int[] _values = [1, 2];

    private NativeBlocks _blocks = new();
    private Process? _game;
    private FakeScriptHost _host = new();
    private FakePlugin? _plugin;

    [SetUp]
    public void SetUp()
    {
        _blocks = new();
        _game = Process.GetCurrentProcess();
        _host = new() { Game = _game };
        _plugin = new(_host);
        _plugin.Initialize();
    }

    [TearDown]
    public void TearDown()
    {
        _plugin?.Shutdown();
        _game?.Dispose();
        _blocks.Dispose();
    }

    // A script can keep the memory of an old process in a variable, so every form throws InvalidOperationException and nothing else.
    [Test]
    public void EveryForm_AfterTheGameProcessChanged_ThrowsInvalidOperation()
    {
        var memory = _plugin!.Memory;
        var module = memory.MainModule;
        var block = _blocks.Allocate([0xE8, 0x10, 0x00, 0x00, 0x00, 0, 0, 0]);
        ChangeProcess();

        Action[] calls =
        [
            () => memory.Read<int>(block),
            () => memory.Read<int>(0L),
            () => memory.Read<int>("kernel32.dll", 0L),
            () => memory.Read<int>(module, 0L),
            () => memory.ReadArray<int>(2, block),
            () => memory.ReadPointer(block),
            () => memory.Deref(block, 0),
            () => memory.ReadString(4, ReadStringType.UTF8, block),
            () => memory.Write(1, block),
            () => memory.WriteArray(_values, block),
            () => memory.Scan(block, 8, "E8"),
            () => memory.Scan("E8"),
            () => memory.Scan(module, "E8"),
            () => memory.ScanAll(block, 8, "E8"),
            () => memory.ScanAll("kernel32.dll", "E8"),
            () => memory.ScanGlobal(block, 8, "E8", 1),
            () => memory.ScanBranch(block, 8, "E8", 1),
            () => memory.ReadGlobal(block),
            () => memory.ReadBranch(block + 1),
            () => _ = memory.MainModule,
            () => _ = memory.Modules["user32.dll"],
            () => _ = memory.Modules.ToArray(),
        ];

        using (Assert.EnterMultipleScope())
        {
            for (int i = 0; i < calls.Length; i++)
            {
                var call = calls[i];
                Assert.That(() => call(), Throws.InvalidOperationException, $"call {i}");
            }
        }
    }

    // The Try forms of a script return false for an old process instead of throwing.
    [Test]
    public void TryForms_AfterTheGameProcessChanged_ReturnFalse()
    {
        var memory = _plugin!.Memory;
        var block = _blocks.Allocate([0xE8, 0x10, 0x00, 0x00, 0x00, 0, 0, 0]);
        ChangeProcess();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(memory.TryRead(out int _, block), Is.False);
            Assert.That(memory.TryReadArray(out int[]? _, 2, block), Is.False);
            Assert.That(memory.TryReadPointer(out _, block), Is.False);
            Assert.That(memory.TryDeref(out _, block, 0), Is.False);
            Assert.That(memory.TryReadString(out _, 4, ReadStringType.UTF8, block), Is.False);
            Assert.That(memory.TryWrite(1, block), Is.False);
            Assert.That(memory.TryWriteArray(_values, block), Is.False);
            Assert.That(memory.TryScan(out _, "E8"), Is.False);
            Assert.That(memory.TryScanGlobal(out _, block, 8, "E8", 1), Is.False);
        }
    }

    // A range of 0 bytes at the first and at the last address of the address space has nothing to search.
    [TestCase(0L)]
    [TestCase(-1L)]
    public void ScanAll_ZeroBytesAtAnEdgeOfTheAddressSpace_ReturnsEmpty(long start)
    {
        Assert.That(_plugin!.Memory.ScanAll(new IntPtr(start), 0, "??"), Is.Empty);
    }

    // A range that starts at the last address or wraps past the top of the address space searches nothing instead of wrapping.
    [TestCase(-1L, 1)]
    [TestCase(-1L, int.MaxValue)]
    [TestCase(-4096L, 8192)]
    public void Scan_ARangeAtTheTopOfTheAddressSpace_ThrowsNotFound(long start, int size)
    {
        var memory = _plugin!.Memory;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => memory.Scan(new IntPtr(start), size, "??"), Throws.InvalidOperationException.With.Message.StartsWith("Can't find the signature ??"));
            Assert.That(memory.ScanAll(new IntPtr(start), size, "??"), Is.Empty);
            Assert.That(memory.TryScan(out _, new IntPtr(start), size, "??"), Is.False);
        }
    }

    // A range at address 0 doesn't have any memory of the process, so the scan finds nothing.
    [Test]
    public void ScanAll_TheFirstPageOfTheAddressSpace_ReturnsEmpty()
    {
        Assert.That(_plugin!.Memory.ScanAll(IntPtr.Zero, 4096, "??"), Is.Empty);
    }

    // A signature longer than any range still parses without a match. The message keeps the whole signature.
    [Test]
    public void Scan_ASignatureOf100000Bytes_ThrowsNotFound()
    {
        var block = _blocks.AllocateZeroed(8);
        string signature = string.Join(" ", Enumerable.Repeat("00", 100_000));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => _plugin!.Memory.Scan(block, 8, signature), Throws.InvalidOperationException.With.Message.Contains(signature));
            Assert.That(_plugin!.Memory.ScanAll(block, 8, signature), Is.Empty);
        }
    }

    // A char that isn't a hex digit is a wildcard, so a signature of only such chars matches at the start of the range.
    [TestCase("??")]
    [TestCase("xx yy")]
    [TestCase("GG")]
    public void Scan_OnlyWildcards_MatchesTheStart(string signature)
    {
        var block = _blocks.Allocate([1, 2, 3, 4]);

        Assert.That(_plugin!.Memory.Scan(block, 4, signature), Is.EqualTo(block));
    }

    // An odd number of digits isn't a signature, whatever form takes it.
    [TestCase("A")]
    [TestCase("ABC")]
    [TestCase("? AB")]
    public void ScanForms_AnOddNumberOfDigits_ThrowFormatException(string signature)
    {
        var memory = _plugin!.Memory;
        var block = _blocks.AllocateZeroed(8);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => memory.Scan(block, 8, signature), Throws.TypeOf<FormatException>());
            Assert.That(() => memory.ScanAllBranch(block, 8, signature), Throws.TypeOf<FormatException>());
            Assert.That(() => memory.TryScanGlobal(out _, block, 8, signature), Throws.TypeOf<FormatException>());
        }
    }

    // The memory takes up to 1073741823 units of a string, so a longer length is a wrong argument, also for the Try form.
    [TestCase(ReadStringType.ASCII)]
    [TestCase(ReadStringType.UTF8)]
    [TestCase(ReadStringType.UTF16)]
    [TestCase(ReadStringType.AutoDetect)]
    public void ReadString_ALengthPastTheLongestString_ThrowsArgumentOutOfRange(ReadStringType type)
    {
        var block = _blocks.AllocateZeroed(8);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => _plugin!.Memory.ReadString(int.MaxValue, type, block), Throws.TypeOf<ArgumentOutOfRangeException>().With.Message.Contains("1073741823"));
            Assert.That(() => _plugin!.Memory.TryReadString(out _, int.MaxValue, type, block), Throws.TypeOf<ArgumentOutOfRangeException>());
        }
    }

    // The memory allocates the array before it reads, so an array past the largest array of .NET Framework runs out of memory.
    [Test]
    public void ReadArray_ALengthPastTheLargestArray_ThrowsOutOfMemory()
    {
        var block = _blocks.AllocateZeroed(8);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => _plugin!.Memory.ReadArray<long>(int.MaxValue, block), Throws.TypeOf<OutOfMemoryException>());
            Assert.That(() => _plugin!.Memory.TryReadArray(out long[]? _, int.MaxValue, block), Throws.TypeOf<OutOfMemoryException>());
        }
    }

    // A string without a 0 inside its length takes the whole length, also when the last char is cut.
    [Test]
    public void ReadString_UnterminatedUtf16WithAnOddByteCount_ReadsTheWholeChars()
    {
        var block = _blocks.Allocate([0x41, 0x00, 0x42, 0x00, 0x43]);

        Assert.That(_plugin!.Memory.ReadString(2, ReadStringType.UTF16, block), Is.EqualTo("AB"));
    }

    // An operand at 0 doesn't read, so the read fails with a message.
    [Test]
    public void ReadGlobalAndReadBranch_AnOperandAtZero_ThrowInvalidOperation()
    {
        var memory = _plugin!.Memory;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => memory.ReadGlobal(IntPtr.Zero), Throws.InvalidOperationException);
            Assert.That(() => memory.ReadBranch(IntPtr.Zero), Throws.InvalidOperationException);
        }
    }

    // The remote memory adds the size of a read to its address with an overflow check, so a read that ends past the top
    // of the address space throws OverflowException, also in a Try form.
    [TestCase(-1L)]
    [TestCase(-3L)]
    public void ReadForms_AReadThatEndsPastTheTopOfTheAddressSpace_ThrowOverflow(long address)
    {
        Assume.That(Environment.Is64BitProcess, "A 32-bit test process has another top of the address space.");
        var memory = _plugin!.Memory;
        var start = new IntPtr(address);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => memory.ReadGlobal(start), Throws.TypeOf<OverflowException>());
            Assert.That(() => memory.ReadBranch(start), Throws.TypeOf<OverflowException>());
            Assert.That(() => memory.Read<int>(start), Throws.TypeOf<OverflowException>());
            Assert.That(() => memory.TryRead(out int _, start), Throws.TypeOf<OverflowException>());
        }
    }

    // The tail counts from the end of the operand, so the largest tail and the largest distance add up without an exception.
    [Test]
    public void ReadBranch_TheLargestTailAndDistance_AddsBoth()
    {
        Assume.That(Environment.Is64BitProcess, "A 32-bit test process wraps past the top.");
        var block = _blocks.Allocate([0xFF, 0xFF, 0xFF, 0x7F]);

        Assert.That(_plugin!.Memory.ReadBranch(block, int.MaxValue), Is.EqualTo(new IntPtr(block.ToInt64() + 4 + int.MaxValue + int.MaxValue)));
    }

    // A distance of int.MinValue reads back to before the operand.
    [Test]
    public void ReadBranch_TheSmallestDistance_CountsBack()
    {
        Assume.That(Environment.Is64BitProcess, "A 32-bit test process can wrap below 0.");
        var block = _blocks.Allocate([0x00, 0x00, 0x00, 0x80]);

        Assert.That(_plugin!.Memory.ReadBranch(block), Is.EqualTo(new IntPtr(block.ToInt64() + 4 + int.MinValue)));
    }

    private void ChangeProcess()
    {
        var next = Process.GetCurrentProcess();
        _host.Game = next;
        _plugin!.Update();
        _host.Game = null;
        next.Dispose();
    }
}
