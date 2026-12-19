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

        Assert.That(Read(watcher), Is.EqualTo(["new"]));
    }

    // The lines of an update are gone on the next update, but Current keeps the last line.
    [Test]
    public void Lines_AfterAnAppend_HasTheNewLinesOnce()
    {
        File.WriteAllText(_path, "");
        FileWatcher watcher = new(_path, _ticks);

        Append("a\nb\n");
        string[] first = Read(watcher);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first, Is.EqualTo(["a", "b"]));
            Assert.That(Read(watcher), Is.Empty);
            Assert.That(watcher.Current, Is.EqualTo("b"));
        }
    }

    // The round of PluginBase.Update() already read the file, so an update of a script list after it waits for the next round.
    [Test]
    public void Update_AfterPluginUpdate_DoesntReadAgain()
    {
        File.WriteAllText(_path, "");
        FileWatcher watcher = new(_path, _ticks);

        Append("a\n");
        _ticks.BeginRound();
        _ = watcher.Update(null);
        _ticks.EndRound();
        Append("b\n");
        bool again = watcher.Update(null);
        string[] sameRound = [.. watcher.Lines];
        _ticks.BeginRound();
        _ = watcher.Update(null);
        _ticks.EndRound();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(again, Is.False);
            Assert.That(sameRound, Is.EqualTo(["a"]));
            Assert.That(watcher.Lines, Is.EqualTo(["b"]));
        }
    }

    // A new line is Current, the line before is Old and Changed is true also on the 1st update, because a line arrived.
    [Test]
    public void Update_ANewLine_SetsCurrentOldAndChanged()
    {
        File.WriteAllText(_path, "");
        FileWatcher watcher = new(_path, _ticks);

        Append("a\n");
        bool first = watcher.Update(null);
        Append("b\nc\n");
        bool second = watcher.Update(null);
        var afterLines = (watcher.Current, watcher.Old, watcher.Changed);
        bool none = watcher.Update(null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first, Is.True);
            Assert.That(second, Is.True);
            Assert.That(afterLines, Is.EqualTo(("c" as object, "a" as object, true)));
            Assert.That(none, Is.False);
            Assert.That((watcher.Current, watcher.Old, watcher.Changed), Is.EqualTo(("c" as object, "c" as object, false)));
        }
    }

    // Reset clears both lines like LiveSplit does and keeps the position, so the old lines don't come back.
    [Test]
    public void Reset_AfterALine_ClearsBothAndKeepsThePosition()
    {
        File.WriteAllText(_path, "");
        FileWatcher watcher = new(_path, _ticks);
        Append("a\n");
        _ = watcher.Update(null);

        watcher.Reset();
        var afterReset = (watcher.Current, watcher.Old);
        bool changed = watcher.Update(null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(afterReset, Is.EqualTo((null as object, null as object)));
            Assert.That(changed, Is.False);
            Assert.That(watcher.Lines, Is.Empty);
        }
    }

    // A game can flush half a line, so the watcher waits for the line break.
    [Test]
    public void Lines_ALineWrittenInTwoParts_ArrivesWhole()
    {
        File.WriteAllText(_path, "");
        FileWatcher watcher = new(_path, _ticks);

        Append("hal");
        string[] half = Read(watcher);
        Append("f\n");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(half, Is.Empty);
            Assert.That(Read(watcher), Is.EqualTo(["half"]));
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
        _ = watcher.Update(null);
        AppendBytes(bytes, 1, bytes.Length - 1);

        Assert.That(Read(watcher), Is.EqualTo(["é"]));
    }

    // A Windows game ends its lines with \r\n, which doesn't leave a \r on the line.
    [Test]
    public void Lines_CrLfAndLf_BothEndALine()
    {
        File.WriteAllText(_path, "");
        FileWatcher watcher = new(_path, _ticks);

        Append("a\r\nb\n");

        Assert.That(Read(watcher), Is.EqualTo(["a", "b"]));
    }

    // A game that starts a new log writes a shorter file, which the watcher reads from the top.
    [Test]
    public void Lines_AFileThatShrank_RestartsAtTheTop()
    {
        File.WriteAllText(_path, "a long old line\n");
        FileWatcher watcher = new(_path, _ticks);

        File.WriteAllText(_path, "new\n");

        Assert.That(Read(watcher), Is.EqualTo(["new"]));
    }

    // A log that the game creates after the script started gets read from its 1st line.
    [Test]
    public void Lines_AFileCreatedLater_ReadsFromItsStart()
    {
        FileWatcher watcher = new(_path, _ticks);
        _ = watcher.Update(null);

        File.WriteAllText(_path, "a\nb\n");

        Assert.That(Read(watcher), Is.EqualTo(["a", "b"]));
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

        Assert.That(Read(watcher), Is.EqualTo(["a"]));
    }

    // Some games start a new log with the 3 bytes of a UTF-8 byte order mark, which isn't part of the 1st line.
    [Test]
    public void Lines_ANewFileWithAByteOrderMark_SkipsTheMark()
    {
        FileWatcher watcher = new(_path, _ticks);

        AppendBytes([0xEF, 0xBB, 0xBF, (byte)'a', (byte)'\n'], 0, 5);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Read(watcher), Is.EqualTo(["a"]));
            Assert.That(watcher.Current, Is.EqualTo("a"));
        }
    }

    // The decoder keeps the 1st byte of the mark until the rest arrives, so the mark still counts as the start.
    [Test]
    public void Lines_AByteOrderMarkSplitAcrossWrites_SkipsTheMark()
    {
        FileWatcher watcher = new(_path, _ticks);

        AppendBytes([0xEF], 0, 1);
        _ = watcher.Update(null);
        AppendBytes([0xBB, 0xBF, (byte)'a', (byte)'\n'], 0, 4);

        Assert.That(Read(watcher), Is.EqualTo(["a"]));
    }

    // A file the game rewrites from the top gets its mark again, which the watcher skips like the 1st time.
    [Test]
    public void Lines_AShrunkFileWithAByteOrderMark_SkipsTheMark()
    {
        File.WriteAllText(_path, "a long old line\n");
        FileWatcher watcher = new(_path, _ticks);

        File.WriteAllText(_path, "new\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

        Assert.That(Read(watcher), Is.EqualTo(["new"]));
    }

    // A mark in the middle of the file is text the game wrote, so only the 1st char of the file gets skipped.
    [Test]
    public void Lines_AByteOrderMarkAfterTheStart_StaysOnTheLine()
    {
        File.WriteAllText(_path, "a\n");
        FileWatcher watcher = new(_path, _ticks);

        AppendBytes([0xEF, 0xBB, 0xBF, (byte)'b', (byte)'\n'], 0, 5);

        Assert.That(Read(watcher), Is.EqualTo(["﻿b"]));
    }

    // é is byte 4096 and 4097, so the read buffer of 4096 bytes ends between the 2 bytes of the char.
    [Test]
    public void Lines_AMultiByteCharAcrossTheReadBuffer_Decodes()
    {
        File.WriteAllText(_path, "");
        FileWatcher watcher = new(_path, _ticks);
        string text = new string('a', 4095) + "é";

        Append(text + "\n");

        Assert.That(Read(watcher), Is.EqualTo([text]));
    }

    // The \r ends the 1st read and the \n starts the 2nd. The line still ends without the \r.
    [Test]
    public void Lines_CrLfAcrossTheReadBuffer_DoesNotKeepTheCr()
    {
        File.WriteAllText(_path, "");
        FileWatcher watcher = new(_path, _ticks);
        string text = new('a', 4095);

        Append(text + "\r\nb\n");

        Assert.That(Read(watcher), Is.EqualTo([text, "b"]));
    }

    // A line of 100,000 chars takes 25 reads that all add to 1 line.
    [Test]
    public void Lines_ALineLongerThanTheReadBuffer_ArrivesWhole()
    {
        File.WriteAllText(_path, "");
        FileWatcher watcher = new(_path, _ticks);
        string text = new('x', 100_000);

        Append(text + "\nend\n");

        Assert.That(Read(watcher), Is.EqualTo([text, "end"]));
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
            Assert.That(Read(watcher), Is.EqualTo(["a", "", ""]));
            Assert.That(watcher.Current, Is.Empty);
        }
    }

    // The half line belongs to the old file, so it doesn't end up in front of the 1st line of the new one.
    [Test]
    public void Lines_AHalfLineThenTheFileShrinks_DropsTheHalfLine()
    {
        File.WriteAllText(_path, "0123456789\n");
        FileWatcher watcher = new(_path, _ticks);

        Append("hal");
        string[] half = Read(watcher);
        File.WriteAllText(_path, "new\n");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(half, Is.Empty);
            Assert.That(Read(watcher), Is.EqualTo(["new"]));
        }
    }

    // The tick that sees the file gone starts over, so a new file that's longer than the old one gets read from its start.
    [Test]
    public void Lines_AFileDeletedAndCreatedAgain_ReadsTheNewFileFromItsStart()
    {
        File.WriteAllText(_path, "old\n");
        FileWatcher watcher = new(_path, _ticks);

        File.Delete(_path);
        string[] gone = Read(watcher);
        File.WriteAllText(_path, "new 1\nnew 2 is longer\n");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(gone, Is.Empty);
            Assert.That(Read(watcher), Is.EqualTo(["new 1", "new 2 is longer"]));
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
            locked = Read(watcher);
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(locked, Is.Empty);
            Assert.That(Read(watcher), Is.EqualTo(["a"]));
        }
    }

    // Contains matches the exact chars of a line of the latest update and returns false for it after the next update.
    [Test]
    public void Contains_TextInALineOfTheLatestUpdate_IsTrueUntilTheNextUpdate()
    {
        File.WriteAllText(_path, "");
        FileWatcher watcher = new(_path, _ticks);

        Append("level loaded: 2\n");
        _ = watcher.Update(null);
        bool latest = watcher.Contains("loaded");
        bool otherCase = watcher.Contains("Loaded");
        _ = watcher.Update(null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(latest, Is.True);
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
        RunTicks(watcher, 10);
        long allocated = long.MaxValue;
        for (int run = 0; run < 3; run++)
        {
            long before = AllocatedBytes();
            RunTicks(watcher, Iterations);
            allocated = Math.Min(allocated, AllocatedBytes() - before);
        }

        Assert.That(allocated, Is.LessThan(Iterations));
    }

    private static void RunTicks(FileWatcher watcher, int count)
    {
        for (int i = 0; i < count; i++)
        {
            _ = watcher.Update(null);
            _ = watcher.Lines;
        }
    }

    private static string[] Read(FileWatcher watcher)
    {
        _ = watcher.Update(null);

        return [.. watcher.Lines];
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
