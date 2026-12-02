using AslHelp.Plugins.Watching;
using NUnit.Framework;
using System;
using System.IO;
using System.Linq;
using System.Text;

namespace AslHelp.Plugins.Tests.Watching;

public sealed class FileWatcherEdgeTests
{
    private string _folder = "";
    private string _path = "";
    private TickCounter _ticks = new();

    [SetUp]
    public void SetUp()
    {
        _folder = Path.Combine(Path.GetTempPath(), "AslHelp.Plugins.Tests", Guid.NewGuid().ToString("N"), "ünï \U0001F600 (x) & y");
        Directory.CreateDirectory(_folder);
        _path = Path.Combine(_folder, "gämé lög.txt");
        _ticks = new();
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(Path.GetDirectoryName(_folder)!, recursive: true);
    }

    // An update inside the interval doesn't read, so the lines of the update before don't count again.
    [Test]
    public void Contains_AnUpdateInsideTheInterval_IsFalse()
    {
        File.WriteAllText(_path, "");
        FileWatcher watcher = new(_path, _ticks) { UpdateInterval = TimeSpan.FromHours(1) };
        File.AppendAllText(_path, "boss dead\n");
        _ = watcher.Update(null);
        bool first = watcher.Contains("boss dead");

        _ = watcher.Update(null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first, Is.True);
            Assert.That(watcher.Contains("boss dead"), Is.False);
            Assert.That(watcher.Lines, Is.Empty);
            Assert.That(watcher.Changed, Is.False);
        }
    }

    // A disabled watcher doesn't read, so its lines are empty and the lines it skipped arrive once it's enabled again.
    [Test]
    public void Lines_ADisabledWatcher_IsEmptyAndGetsTheSkippedLinesLater()
    {
        File.WriteAllText(_path, "");
        FileWatcher watcher = new(_path, _ticks);
        File.AppendAllText(_path, "a\n");
        _ = watcher.Update(null);

        watcher.Enabled = false;
        File.AppendAllText(_path, "b\n");
        _ = watcher.Update(null);
        string[] disabled = [.. watcher.Lines];
        watcher.Enabled = true;
        _ = watcher.Update(null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(disabled, Is.Empty);
            Assert.That(watcher.Lines, Is.EqualTo(["b"]));
            Assert.That((watcher.Old, watcher.Current), Is.EqualTo(("a", "b")));
        }
    }

    // A path with spaces, accents and an emoji reads like any path.
    [Test]
    public void Lines_AFileInAFolderWithUnicodeAndSpaces_Reads()
    {
        File.WriteAllText(_path, "");
        FileWatcher watcher = new(_path, _ticks);

        File.AppendAllText(_path, "größe \U0001F600\n", new UTF8Encoding(false));
        _ = watcher.Update(null);

        Assert.That(watcher.Lines, Is.EqualTo(["größe \U0001F600"]));
    }

    // 100,000 lines in 1 append arrive in 1 update in their order, with the last as Current.
    [Test]
    public void Lines_100000LinesInOneAppend_ArriveInOrder()
    {
        const int Count = 100_000;

        File.WriteAllText(_path, "");
        FileWatcher watcher = new(_path, _ticks);
        string[] lines = [.. Enumerable.Range(0, Count).Select(i => "line " + i)];

        File.AppendAllText(_path, string.Join("\n", lines) + "\n");
        _ = watcher.Update(null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(watcher.Lines, Is.EqualTo(lines));
            Assert.That(watcher.Current, Is.EqualTo("line " + (Count - 1)));
        }
    }
}
