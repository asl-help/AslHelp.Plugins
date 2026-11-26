using AslHelp.Plugins.Watching;
using NUnit.Framework;
using System;
using System.IO;
using System.Text;

namespace AslHelp.Plugins.Tests.Watching;

public sealed class FileWatcherTests
{
    private string _folder = "";
    private string _path = "";
    private TickCounter _ticks = new();

    [SetUp]
    public void SetUp()
    {
        _folder = Path.Combine(Path.GetTempPath(), "AslHelp.Plugins.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
        _path = Path.Combine(_folder, "game.log");
        _ticks = new();
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_folder, recursive: true);
    }

    // The game wrote the old lines before the script started, so only new lines count.
    [Test]
    public void Lines_AFileWithOldLines_StartsAtTheEnd()
    {
        File.WriteAllText(_path, "old 1\nold 2\n");
        FileWatcher watcher = new(_path, _ticks);

        Append("new\n");

        Assert.That(watcher.Lines, Is.EqualTo(["new"]));
    }

    // The lines of a tick are gone on the next tick, but Last keeps the last line.
    [Test]
    public void Lines_AfterAnAppend_HasTheNewLinesOnce()
    {
        File.WriteAllText(_path, "");
        FileWatcher watcher = new(_path, _ticks);

        Append("a\nb\n");
        string[] first = [.. watcher.Lines];
        _ticks.Advance();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first, Is.EqualTo(["a", "b"]));
            Assert.That(watcher.Lines, Is.Empty);
            Assert.That(watcher.Last, Is.EqualTo("b"));
        }
    }

    // The watcher reads once per tick, so an append between 2 uses waits for the next tick.
    [Test]
    public void Lines_TwiceInOneTick_ReadsTheFileOnce()
    {
        File.WriteAllText(_path, "");
        FileWatcher watcher = new(_path, _ticks);

        Append("a\n");
        _ = watcher.Lines;
        Append("b\n");
        string[] sameTick = [.. watcher.Lines];
        _ticks.Advance();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(sameTick, Is.EqualTo(["a"]));
            Assert.That(watcher.Lines, Is.EqualTo(["b"]));
        }
    }

    // A game can flush half a line, so the watcher waits for the line break.
    [Test]
    public void Lines_ALineWrittenInTwoParts_ArrivesWhole()
    {
        File.WriteAllText(_path, "");
        FileWatcher watcher = new(_path, _ticks);

        Append("hal");
        string[] half = [.. watcher.Lines];
        _ticks.Advance();
        Append("f\n");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(half, Is.Empty);
            Assert.That(watcher.Lines, Is.EqualTo(["half"]));
        }
    }

    // The decoder keeps the 1st byte of a 2-byte char until the 2nd byte arrives.
    [Test]
    public void Lines_AMultiByteCharSplitAcrossWrites_Decodes()
    {
        File.WriteAllText(_path, "");
        FileWatcher watcher = new(_path, _ticks);
        byte[] bytes = Encoding.UTF8.GetBytes("é\n");

        AppendBytes(bytes, 0, 1);
        _ = watcher.Lines;
        _ticks.Advance();
        AppendBytes(bytes, 1, bytes.Length - 1);

        Assert.That(watcher.Lines, Is.EqualTo(["é"]));
    }

    // A Windows game ends its lines with \r\n, which doesn't leave a \r on the line.
    [Test]
    public void Lines_CrLfAndLf_BothEndALine()
    {
        File.WriteAllText(_path, "");
        FileWatcher watcher = new(_path, _ticks);

        Append("a\r\nb\n");

        Assert.That(watcher.Lines, Is.EqualTo(["a", "b"]));
    }

    // A game that starts a new log writes a shorter file, which the watcher reads from the top.
    [Test]
    public void Lines_AFileThatShrank_RestartsAtTheTop()
    {
        File.WriteAllText(_path, "a long old line\n");
        FileWatcher watcher = new(_path, _ticks);

        File.WriteAllText(_path, "new\n");

        Assert.That(watcher.Lines, Is.EqualTo(["new"]));
    }

    // A log that the game creates after the script started gets read from its 1st line.
    [Test]
    public void Lines_AFileCreatedLater_ReadsFromItsStart()
    {
        FileWatcher watcher = new(_path, _ticks);
        _ = watcher.Lines;
        _ticks.Advance();

        File.WriteAllText(_path, "a\nb\n");

        Assert.That(watcher.Lines, Is.EqualTo(["a", "b"]));
    }

    // A game keeps its log open while it writes, with only read sharing.
    [Test]
    public void Lines_AFileTheWriterKeepsOpen_StillReads()
    {
        using FileStream writer = new(_path, FileMode.Create, FileAccess.Write, FileShare.Read);
        FileWatcher watcher = new(_path, _ticks);

        byte[] bytes = Encoding.UTF8.GetBytes("a\n");
        writer.Write(bytes, 0, bytes.Length);
        writer.Flush();

        Assert.That(watcher.Lines, Is.EqualTo(["a"]));
    }

    // Some games start a new log with the 3 bytes of a UTF-8 byte order mark, which isn't part of the 1st line.
    [Test]
    public void Lines_ANewFileWithAByteOrderMark_SkipsTheMark()
    {
        FileWatcher watcher = new(_path, _ticks);

        AppendBytes([0xEF, 0xBB, 0xBF, (byte)'a', (byte)'\n'], 0, 5);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(watcher.Lines, Is.EqualTo(["a"]));
            Assert.That(watcher.Last, Is.EqualTo("a"));
        }
    }

    // The decoder keeps the 1st byte of the mark until the rest arrives, so the mark still counts as the start.
    [Test]
    public void Lines_AByteOrderMarkSplitAcrossWrites_SkipsTheMark()
    {
        FileWatcher watcher = new(_path, _ticks);

        AppendBytes([0xEF], 0, 1);
        _ = watcher.Lines;
        _ticks.Advance();
        AppendBytes([0xBB, 0xBF, (byte)'a', (byte)'\n'], 0, 4);

        Assert.That(watcher.Lines, Is.EqualTo(["a"]));
    }

    // A file the game rewrites from the top gets its mark again, which the watcher skips like the 1st time.
    [Test]
    public void Lines_AShrunkFileWithAByteOrderMark_SkipsTheMark()
    {
        File.WriteAllText(_path, "a long old line\n");
        FileWatcher watcher = new(_path, _ticks);

        File.WriteAllText(_path, "new\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        Assert.That(watcher.Lines, Is.EqualTo(["new"]));
    }

    // A mark in the middle of the file is text the game wrote, so only the 1st char of the file gets skipped.
    [Test]
    public void Lines_AByteOrderMarkAfterTheStart_StaysOnTheLine()
    {
        File.WriteAllText(_path, "a\n");
        FileWatcher watcher = new(_path, _ticks);

        AppendBytes([0xEF, 0xBB, 0xBF, (byte)'b', (byte)'\n'], 0, 5);

        Assert.That(watcher.Lines, Is.EqualTo(["﻿b"]));
    }

    // é is byte 4096 and 4097, so the read buffer of 4096 bytes ends between the 2 bytes of the char.
    [Test]
    public void Lines_AMultiByteCharAcrossTheReadBuffer_Decodes()
    {
        File.WriteAllText(_path, "");
        FileWatcher watcher = new(_path, _ticks);
        string text = new string('a', 4095) + "é";

        Append(text + "\n");

        Assert.That(watcher.Lines, Is.EqualTo([text]));
    }

    // The \r ends the 1st read and the \n starts the 2nd. The line still ends without the \r.
    [Test]
    public void Lines_CrLfAcrossTheReadBuffer_DoesNotKeepTheCr()
    {
        File.WriteAllText(_path, "");
        FileWatcher watcher = new(_path, _ticks);
        string text = new('a', 4095);

        Append(text + "\r\nb\n");

        Assert.That(watcher.Lines, Is.EqualTo([text, "b"]));
    }

    // A line of 100,000 chars takes 25 reads that all add to 1 line.
    [Test]
    public void Lines_ALineLongerThanTheReadBuffer_ArrivesWhole()
    {
        File.WriteAllText(_path, "");
        FileWatcher watcher = new(_path, _ticks);
        string text = new('x', 100_000);

        Append(text + "\nend\n");

        Assert.That(watcher.Lines, Is.EqualTo([text, "end"]));
    }

    // 2 line breaks in a row are an empty line, which counts like any other line.
    [Test]
    public void Lines_EmptyLines_AreKept()
    {
        File.WriteAllText(_path, "");
        FileWatcher watcher = new(_path, _ticks);

        Append("a\n\n\r\n");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(watcher.Lines, Is.EqualTo(["a", "", ""]));
            Assert.That(watcher.Last, Is.Empty);
        }
    }

    // The half line belongs to the old file, so it doesn't end up in front of the 1st line of the new one.
    [Test]
    public void Lines_AHalfLineThenTheFileShrinks_DropsTheHalfLine()
    {
        File.WriteAllText(_path, "0123456789\n");
        FileWatcher watcher = new(_path, _ticks);

        Append("hal");
        string[] half = [.. watcher.Lines];
        _ticks.Advance();
        File.WriteAllText(_path, "new\n");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(half, Is.Empty);
            Assert.That(watcher.Lines, Is.EqualTo(["new"]));
        }
    }

    // The tick that sees the file gone starts over, so a new file that's longer than the old one gets read from its start.
    [Test]
    public void Lines_AFileDeletedAndCreatedAgain_ReadsTheNewFileFromItsStart()
    {
        File.WriteAllText(_path, "old\n");
        FileWatcher watcher = new(_path, _ticks);

        File.Delete(_path);
        string[] gone = [.. watcher.Lines];
        _ticks.Advance();
        File.WriteAllText(_path, "new 1\nnew 2 is longer\n");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(gone, Is.Empty);
            Assert.That(watcher.Lines, Is.EqualTo(["new 1", "new 2 is longer"]));
        }
    }

    // A writer that doesn't share the file makes the open fail, so the lines wait for the next tick instead of getting lost.
    [Test]
    public void Lines_AFileTheWriterLocks_ReadsTheLinesOnTheNextTick()
    {
        File.WriteAllText(_path, "");
        FileWatcher watcher = new(_path, _ticks);
        string[] locked;

        using (FileStream writer = new(_path, FileMode.Append, FileAccess.Write, FileShare.None))
        {
            byte[] bytes = Encoding.UTF8.GetBytes("a\n");
            writer.Write(bytes, 0, bytes.Length);
            writer.Flush();
            locked = [.. watcher.Lines];
        }

        _ticks.Advance();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(locked, Is.Empty);
            Assert.That(watcher.Lines, Is.EqualTo(["a"]));
        }
    }

    // Contains matches the exact chars of a line of this tick and returns false for it on the next tick.
    [Test]
    public void Contains_TextInALineOfThisTick_IsTrueOnlyThisTick()
    {
        File.WriteAllText(_path, "");
        FileWatcher watcher = new(_path, _ticks);

        Append("level loaded: 2\n");
        bool thisTick = watcher.Contains("loaded");
        bool otherCase = watcher.Contains("Loaded");
        _ticks.Advance();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(thisTick, Is.True);
            Assert.That(otherCase, Is.False);
            Assert.That(watcher.Contains("loaded"), Is.False);
        }
    }

    // A run stays under 1 byte per tick only when an unchanged file doesn't allocate.
    [Test]
    public void Lines_AnUnchangedFile_AllocatesNothing()
    {
        const int Iterations = 100_000;

        File.WriteAllText(_path, "a\n");
        FileWatcher watcher = new(_path, _ticks);

        AppDomain.MonitoringIsEnabled = true;
        RunTicks(watcher, _ticks, 10);
        long allocated = long.MaxValue;
        for (int run = 0; run < 3; run++)
        {
            long before = AllocatedBytes();
            RunTicks(watcher, _ticks, Iterations);
            allocated = Math.Min(allocated, AllocatedBytes() - before);
        }

        Assert.That(allocated, Is.LessThan(Iterations));
    }

    private static void RunTicks(FileWatcher watcher, TickCounter ticks, int count)
    {
        for (int i = 0; i < count; i++)
        {
            ticks.Advance();
            _ = watcher.Lines;
        }
    }

    // Collect first, because the monitor only adds the allocations of a thread to the total at a collection.
    private static long AllocatedBytes()
    {
        GC.Collect();

        return AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
    }

    private void Append(string text)
    {
        File.AppendAllText(_path, text);
    }

    private void AppendBytes(byte[] bytes, int start, int count)
    {
        using FileStream stream = new(_path, FileMode.Append, FileAccess.Write);
        stream.Write(bytes, start, count);
    }
}
