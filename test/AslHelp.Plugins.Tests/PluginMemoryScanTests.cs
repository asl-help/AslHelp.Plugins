using NUnit.Framework;
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace AslHelp.Plugins.Tests;

// Scan blocks of the test process, so the bytes of a test can't match anywhere else in the range.
public sealed class PluginMemoryScanTests
{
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

    // The block has the signature at 2 and at 6, so the 1st match plus the offset is 2 + 1.
    [Test]
    public void Scan_ARange_ReturnsTheFirstMatchPlusOffset()
    {
        var block = _blocks.Allocate([0, 0, 0xAB, 0xCD, 0, 0, 0xAB, 0xCD]);

        Assert.That(_plugin!.Memory.Scan(block, 8, "AB CD", 1), Is.EqualTo(block + 3));
    }

    // ?? matches any byte, the grammar of AslHelp.Memory.
    [Test]
    public void Scan_WithWildcards_MatchesAnyByte()
    {
        var block = _blocks.Allocate([0, 0xAB, 0x17, 0xCD]);

        Assert.That(_plugin!.Memory.Scan(block, 4, "AB ?? CD"), Is.EqualTo(block + 1));
    }

    // The message has the signature and the range, so the author sees what didn't match where.
    [Test]
    public void Scan_NoMatch_ThrowsWithTheSignatureAndTheTarget()
    {
        var block = _blocks.AllocateZeroed(8);

        Assert.That(
            () => _plugin!.Memory.Scan(block, 8, "AB CD"),
            Throws.InvalidOperationException.With.Message.EqualTo($"Can't find the signature AB CD in the 8 bytes at 0x{block.ToInt64():X}."));
    }

    // The module form puts the module in the message.
    [Test]
    public void Scan_NoMatchInAModule_ThrowsWithTheModule()
    {
        Assert.That(
            () => _plugin!.Memory.Scan("kernel32.dll", "AB CD EF 01 23 45 67 89 AB CD EF 01 23 45 67 89"),
            Throws.InvalidOperationException.With.Message.StartsWith("Can't find the signature AB CD")
                .And.Message.EndsWith("in module kernel32.dll.").IgnoreCase);
    }

    // An odd number of digits, 0x bytes and a char that isn't hex aren't a signature, so the message shows the wrong token.
    [TestCase("AB C", "C")]
    [TestCase("0x48 0x8B 0x05", "0x48")]
    [TestCase("48 8B 0G", "0G")]
    public void Scan_AnInvalidSignature_ThrowsWithTheToken(string signature, string token)
    {
        var block = _blocks.AllocateZeroed(8);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                () => _plugin!.Memory.Scan(block, 8, signature),
                Throws.TypeOf<FormatException>().With.Message.StartsWith($"'{token}' in the signature '{signature}'"));
            Assert.That(
                () => _plugin!.Memory.ScanAll(block, 8, signature),
                Throws.TypeOf<FormatException>().With.Message.StartsWith($"'{token}' in the signature '{signature}'"));
        }
    }

    // An empty signature doesn't have a byte to search for.
    [TestCase("")]
    [TestCase("  ")]
    public void Scan_AnEmptySignature_ThrowsFormatException(string signature)
    {
        var block = _blocks.AllocateZeroed(8);

        Assert.That(() => _plugin!.Memory.Scan(block, 8, signature), Throws.TypeOf<FormatException>());
    }

    // The main module starts with the DOS header, so the 1st match of MZ is its base.
    [Test]
    public void Scan_TheMainModule_FindsTheDosHeader()
    {
        Assert.That(_plugin!.Memory.Scan("4D 5A"), Is.EqualTo(_plugin.Memory.MainModule.Base));
    }

    // Windows returns the whole heap region of the block, so a match right after the range is readable but outside of it.
    [Test]
    public void Scan_AMatchPastTheRange_IsNotReturned()
    {
        var block = _blocks.Allocate([0, 0, 0, 0, 0xAB, 0xCD, 0, 0]);

        Assert.That(_plugin!.Memory.ScanAll(block, 5, "AB CD"), Is.Empty);
    }

    // A match before the range is outside of it too, even when the region starts before the range.
    [Test]
    public void Scan_AMatchBeforeTheRange_IsNotReturned()
    {
        var block = _blocks.Allocate([0xAB, 0xCD, 0, 0, 0, 0, 0, 0]);

        Assert.That(_plugin!.Memory.ScanAll(block + 1, 7, "AB CD"), Is.Empty);
    }

    // ScanAll returns every match in the order of the addresses.
    [Test]
    public void ScanAll_TwoMatches_ReturnsBothInOrder()
    {
        var block = _blocks.Allocate([0xAB, 0xCD, 0, 0xAB, 0xCD, 0]);

        Assert.That(_plugin!.Memory.ScanAll(block, 6, "AB CD"), Is.EqualTo([block, block + 3]));
    }

    // ScanAll returns no matches instead of a throw.
    [Test]
    public void ScanAll_NoMatch_ReturnsEmpty()
    {
        var block = _blocks.Allocate([0xAB, 0xCD, 0, 0xAB, 0xCD, 0]);

        Assert.That(_plugin!.Memory.ScanAll(block, 6, "EF"), Is.Empty);
    }

    // A negative offset counts back from the match, like the start of an instruction before the signature.
    [Test]
    public void Scan_ANegativeOffset_CountsBackFromTheMatch()
    {
        var block = _blocks.Allocate([0, 0, 0xAB, 0xCD]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_plugin!.Memory.Scan(block, 4, "AB CD", -2), Is.EqualTo(block));
            Assert.That(_plugin.Memory.ScanAll(block, 4, "AB CD", -2), Is.EqualTo([block]));
        }
    }

    // Lowercase digits and missing spaces are the same signature, the grammar of AslHelp.Memory.
    [TestCase("ab cd")]
    [TestCase("ABCD")]
    [TestCase("  AB\tCD  ")]
    public void Scan_AnotherSpellingOfTheSignature_FindsTheSameMatch(string signature)
    {
        var block = _blocks.Allocate([0, 0xAB, 0xCD, 0]);

        Assert.That(_plugin!.Memory.Scan(block, 4, signature), Is.EqualTo(block + 1));
    }

    // A signature of only wildcards matches at every byte that leaves room for the whole signature.
    [Test]
    public void ScanAll_OnlyWildcards_MatchesAtEveryStart()
    {
        var block = _blocks.Allocate([1, 2, 3, 4]);

        Assert.That(_plugin!.Memory.ScanAll(block, 4, "?? ??"), Is.EqualTo([block, block + 1, block + 2]));
    }

    // A signature longer than the range can't fit, so the scan finds nothing instead of reading past the range.
    [Test]
    public void ScanAll_ASignatureLongerThanTheRange_ReturnsEmpty()
    {
        var block = _blocks.Allocate([0xAB, 0xCD, 0xEF, 0x01]);

        Assert.That(_plugin!.Memory.ScanAll(block, 2, "AB CD EF"), Is.Empty);
    }

    // 0 bytes can't have a match, so Scan throws with the size.
    [Test]
    public void Scan_ASizeOfZero_ThrowsNotFound()
    {
        var block = _blocks.Allocate([0xAB]);

        Assert.That(() => _plugin!.Memory.Scan(block, 0, "AB"), Throws.InvalidOperationException.With.Message.Contains("in the 0 bytes"));
    }

    // 0 bytes can't have a match, so ScanAll returns empty.
    [Test]
    public void ScanAll_ASizeOfZero_ReturnsEmpty()
    {
        var block = _blocks.Allocate([0xAB]);

        Assert.That(_plugin!.Memory.ScanAll(block, 0, "AB"), Is.Empty);
    }

    // Scan and ScanAll throw for a negative size before they read.
    [Test]
    public void Scan_ANegativeSize_ThrowsArgumentOutOfRange()
    {
        var block = _blocks.Allocate([0xAB]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => _plugin!.Memory.Scan(block, -1, "AB"), Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(() => _plugin!.Memory.ScanAll(block, -1, "AB"), Throws.TypeOf<ArgumentOutOfRangeException>());
        }
    }

    // A range past the top of the address space wraps to a lower end, so the scan has nothing to search.
    [Test]
    public void Scan_ARangeThatWrapsAroundTheAddressSpace_ThrowsNotFound()
    {
        Assert.That(
            () => _plugin!.Memory.Scan(new IntPtr(-16), 32, "AB"),
            Throws.InvalidOperationException.With.Message.StartsWith("Can't find the signature AB in the 32 bytes at"));
    }

    // mov rax, [rip + 0x100] at the block: the global is 0x100 after the end of the 7-byte instruction.
    [Test]
    public void ReadGlobal_ARipRelativeOperand_ReturnsTheGlobal()
    {
        Assume.That(Environment.Is64BitProcess, "A 32-bit test process reads the operand as an absolute address.");
        var block = _blocks.Allocate([0x48, 0x8B, 0x05, 0x00, 0x01, 0x00, 0x00]);

        var operand = _plugin!.Memory.Scan(block, 7, "48 8B 05", 3);

        Assert.That(_plugin.Memory.ReadGlobal(operand), Is.EqualTo(block + 7 + 0x100));
    }

    // cmp byte [rip + 0x100], 1 ends 1 byte after the operand, so the size is 5.
    [Test]
    public void ReadGlobal_WithASize_CountsFromTheInstructionEnd()
    {
        Assume.That(Environment.Is64BitProcess, "A 32-bit test process reads the operand as an absolute address.");
        var block = _blocks.Allocate([0x80, 0x3D, 0x00, 0x01, 0x00, 0x00, 0x01]);

        Assert.That(_plugin!.Memory.ReadGlobal(block + 2, 5), Is.EqualTo(block + 7 + 0x100));
    }

    // call -0x20 at the block: the target is 0x20 before the end of the 5-byte instruction.
    [Test]
    public void ReadBranch_ANearCall_ReturnsTheTarget()
    {
        var block = _blocks.Allocate([0xE8, 0xE0, 0xFF, 0xFF, 0xFF]);

        Assert.That(_plugin!.Memory.ReadBranch(block + 1), Is.EqualTo(block + 5 - 0x20));
    }

    // ScanGlobal scans and reads in 1 call: mov rax, [rip + 0x100] gives the global 0x100 after the instruction.
    [Test]
    public void ScanGlobal_AMovOfAGlobal_ReturnsTheGlobal()
    {
        Assume.That(Environment.Is64BitProcess, "A 32-bit test process reads the operand as an absolute address.");
        var block = _blocks.Allocate([0x90, 0x48, 0x8B, 0x05, 0x00, 0x01, 0x00, 0x00]);

        Assert.That(_plugin!.Memory.ScanGlobal(block, 8, "48 8B 05 ?? ?? ?? ??", 3), Is.EqualTo(block + 8 + 0x100));
    }

    // cmp byte [rip + 0x100], 1 ends 1 byte after the operand, so the tail is 5.
    [Test]
    public void ScanGlobal_WithATail_CountsFromTheInstructionEnd()
    {
        Assume.That(Environment.Is64BitProcess, "A 32-bit test process reads the operand as an absolute address.");
        var block = _blocks.Allocate([0x80, 0x3D, 0x00, 0x01, 0x00, 0x00, 0x01]);

        Assert.That(_plugin!.Memory.ScanGlobal(block, 7, "80 3D", 2, 5), Is.EqualTo(block + 7 + 0x100));
    }

    // ScanBranch gives the target of the call: 0x20 before the end of the 5-byte instruction.
    [Test]
    public void ScanBranch_ANearCall_ReturnsTheTarget()
    {
        var block = _blocks.Allocate([0x90, 0xE8, 0xE0, 0xFF, 0xFF, 0xFF]);

        Assert.That(_plugin!.Memory.ScanBranch(block, 6, "E8 ?? ?? ?? ??", 1), Is.EqualTo(block + 6 - 0x20));
    }

    // The All forms give the target of every match in the order of the memory.
    [Test]
    public void ScanAllBranch_TwoCalls_ReturnsBothTargetsInOrder()
    {
        var block = _blocks.Allocate([0xE8, 0x10, 0x00, 0x00, 0x00, 0xE8, 0x20, 0x00, 0x00, 0x00]);

        Assert.That(_plugin!.Memory.ScanAllBranch(block, 10, "E8 ?? ?? ?? ??", 1), Is.EqualTo([block + 5 + 0x10, block + 10 + 0x20]));
    }

    // A scan without a match throws like Scan, with the signature.
    [Test]
    public void ScanGlobalAndScanBranch_NoMatch_ThrowWithTheSignature()
    {
        var block = _blocks.Allocate([0x90, 0x90]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => _plugin!.Memory.ScanGlobal(block, 2, "48 8B 05", 3), Throws.InvalidOperationException.With.Message.Contains("48 8B 05"));
            Assert.That(() => _plugin!.Memory.ScanBranch(block, 2, "E8", 1), Throws.InvalidOperationException.With.Message.Contains("E8"));
            Assert.That(_plugin!.Memory.ScanAllGlobal(block, 2, "48 8B 05", 3), Is.Empty);
        }
    }

    // ScanAll reads while the script enumerates, so bytes written after the call and before the foreach still match.
    [Test]
    public void ScanAll_EnumeratedAfterAWrite_SeesTheNewBytes()
    {
        var block = _blocks.AllocateZeroed(8);

        var matches = _plugin!.Memory.ScanAll(block, 8, "AB CD");
        Marshal.WriteInt16(block, 4, unchecked((short)0xCDAB));

        Assert.That(matches, Is.EqualTo([block + 4]));
    }

    // The enumeration of a game process that changed ends instead of throwing in the middle of a foreach.
    [Test]
    public void ScanAll_EnumeratedAfterTheGameProcessChanged_IsEmpty()
    {
        var block = _blocks.Allocate([0xE8, 0x10, 0x00, 0x00, 0x00]);
        var matches = _plugin!.Memory.ScanAllBranch(block, 5, "E8", 1);
        using var next = Process.GetCurrentProcess();
        _host.Game = next;
        _plugin.Update();

        Assert.That(matches, Is.Empty);
    }

    // The Try forms return false without a match and still throw for a wrong argument.
    [Test]
    public void TryScanGlobalAndTryScanBranch_AMatchNoMatchAndAWrongTail_ReturnOrThrow()
    {
        var memory = _plugin!.Memory;
        var block = _blocks.Allocate([0xE8, 0x10, 0x00, 0x00, 0x00]);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((memory.TryScanBranch(out var target, block, 5, "E8", 1), target), Is.EqualTo((true, block + 5 + 0x10)));
            Assert.That((memory.TryScanBranch(out target, block, 5, "E9", 1), target), Is.EqualTo((false, IntPtr.Zero)));
            Assert.That((memory.TryScanGlobal(out target, "missing.dll", "E8", 1), target), Is.EqualTo((false, IntPtr.Zero)));
            Assert.That(() => memory.TryScanGlobal(out _, block, 5, "E8", 1, 3), Throws.TypeOf<ArgumentOutOfRangeException>());
        }
    }

    // A 2nd foreach scans again, so it sees the bytes of its own time.
    [Test]
    public void ScanAll_EnumeratedTwice_ScansAgain()
    {
        var block = _blocks.Allocate([0xAB, 0xCD, 0, 0, 0, 0]);
        var matches = _plugin!.Memory.ScanAll(block, 6, "AB CD");

        IntPtr[] first = [.. matches];
        Marshal.WriteInt16(block, 4, unchecked((short)0xCDAB));
        IntPtr[] second = [.. matches];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first, Is.EqualTo([block]));
            Assert.That(second, Is.EqualTo([block, block + 4]));
        }
    }

    // A foreach that is in the middle of the matches ends when the game process changes.
    [Test]
    public void ScanAll_TheGameProcessChangesBetweenTwoMatches_Ends()
    {
        var block = _blocks.Allocate([0xAB, 0xCD, 0xAB, 0xCD]);
        using var matches = _plugin!.Memory.ScanAll(block, 4, "AB CD").GetEnumerator();
        bool first = matches.MoveNext();

        using var next = Process.GetCurrentProcess();
        _host.Game = next;
        _plugin.Update();

        Assert.That((first, matches.MoveNext()), Is.EqualTo((true, false)));
    }

    // A match whose operand doesn't read is left out, so 1 bad match doesn't end the foreach of a script.
    [Test]
    public void ScanAllBranch_AMatchWhoseOperandDoesntRead_IsLeftOut()
    {
        var memory = _plugin!.Memory;
        var block = _blocks.Allocate([0xE8, 0x10, 0x00, 0x00, 0x00]);
        int[] offsets = [int.MinValue + 0x100, int.MaxValue - 0x100, 0x40000000, -0x40000000];
        int unreadable = Array.Find(offsets, offset => !memory.TryRead(out int _, block + offset));
        Assume.That(unreadable, Is.Not.Zero, "Every probed address reads.");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(memory.ScanAllBranch(block, 5, "E8", unreadable), Is.Empty);
            Assert.That(memory.TryScanBranch(out _, block, 5, "E8", unreadable), Is.False);
            Assert.That(() => memory.ScanBranch(block, 5, "E8", unreadable), Throws.InvalidOperationException);
        }
    }

    // A wrong argument throws its own exception before the game counts: a missing module or a changed process.
    [Test]
    public void Scan_AWrongArgumentAndAMissingModule_ThrowsForTheArgument()
    {
        var memory = _plugin!.Memory;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => memory.ScanGlobal("missing.dll", "E8", 0, 3), Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(() => memory.ScanAll("missing.dll", "E"), Throws.TypeOf<FormatException>());
            Assert.That(() => memory.ReadGlobal(IntPtr.Zero, 3), Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(() => memory.ReadBranch(IntPtr.Zero, 0), Throws.TypeOf<ArgumentOutOfRangeException>());
        }
    }

    // The Try forms of a module and of a range return false after the game process changed.
    [Test]
    public void TryScan_AModuleOrARangeAfterTheGameProcessChanged_ReturnsFalse()
    {
        var memory = _plugin!.Memory;
        var main = memory.MainModule;
        var block = _blocks.Allocate([0xE8, 0x10, 0x00, 0x00, 0x00]);
        using var next = Process.GetCurrentProcess();
        _host.Game = next;
        _plugin.Update();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(memory.TryScan(out _, main, "4D 5A"), Is.False);
            Assert.That(memory.TryScan(out _, block, 5, "E8"), Is.False);
            Assert.That(memory.TryScanBranch(out _, block, 5, "E8", 1), Is.False);
        }
    }

    // A module works as its name does.
    [Test]
    public void Scan_AModule_FindsTheSameMatchAsItsName()
    {
        var memory = _plugin!.Memory;
        var kernel32 = memory.Modules["kernel32.dll"];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(memory.Scan(kernel32, "4D 5A 90 00"), Is.EqualTo(memory.Scan("kernel32.dll", "4D 5A 90 00")));
            Assert.That(memory.TryScan(out var found, kernel32, "4D 5A 90 00") ? found : IntPtr.Zero, Is.EqualTo(kernel32.Base));
        }
    }
}
