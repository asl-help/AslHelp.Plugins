using AslHelp.Logging;
using AslHelp.Plugins.Logging;
using NUnit.Framework;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace AslHelp.Plugins.Tests.Logging;

public sealed class PluginLogTests
{
    private string _folder = "";
    private TraceRecorder? _trace;

    [SetUp]
    public void SetUp()
    {
        _folder = Path.Combine(Path.GetTempPath(), "AslHelp.Plugins.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
        _trace = new();
    }

    [TearDown]
    public void TearDown()
    {
        _trace?.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    // The plugin and the script share the file through 2 loggers, so each line appears once under its own label.
    [Test]
    public void Write_ThePluginAndTheScriptIntoOneFile_LabelsEachLineOnce()
    {
        string path = Path.Combine(_folder, "run.log");
        using (PluginLog log = new("Game", LogLevel.Information, _folder, new FakeScriptHost()))
        {
            log.AddFile("run.log", level: null, maxLines: 100, linesToErase: 10).Unwrap();

            log.Write(LogLevel.Information, "unreal version: 4.27.2");
            log.WriteScript("hp: 5");
            log.WriteToFiles(LogLevel.Information, "file: line");
        }

        string[] lines = File.ReadAllLines(path);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(lines, Has.Length.EqualTo(3));
            Assert.That(lines[0], Does.EndWith("[info] [asl-help] unreal version: 4.27.2"));
            Assert.That(lines[1], Does.EndWith("[info] [Game] hp: 5"));
            Assert.That(lines[2], Does.EndWith("[info] [Game] file: line"));
            Assert.That(_trace!.Texts, Is.EqualTo(["[info] [asl-help] unreal version: 4.27.2", "[info] [Game] hp: 5"]));
        }
    }

    // Every line of 4 plugin threads and 4 script threads with 250 lines each reaches the file.
    [Test]
    public void Write_FromEightThreadsIntoOneFile_WritesEveryLine()
    {
        string path = Path.Combine(_folder, "run.log");
        using (PluginLog log = new("Game", LogLevel.Information, _folder, new FakeScriptHost()))
        {
            log.AddFile("run.log", level: null, maxLines: 4096, linesToErase: 512).Unwrap();

            Parallel.For(0, 8, thread =>
            {
                for (int i = 0; i < 250; i++)
                {
                    if (thread % 2 == 0)
                    {
                        log.Write(LogLevel.Information, $"plugin {thread}:{i}");
                    }
                    else
                    {
                        log.WriteScript($"script {thread}:{i}");
                    }
                }
            });
        }

        string[] lines = File.ReadAllLines(path);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(lines.Count(static line => line.Contains("[asl-help] plugin ")), Is.EqualTo(1000));
            Assert.That(lines.Count(static line => line.Contains("[Game] script ")), Is.EqualTo(1000));
        }
    }

    // A file that opens while other threads write misses some lines or gets them, but no write throws.
    [Test]
    public void AddFile_WhileOtherThreadsWrite_DoesntThrow()
    {
        using PluginLog log = new("Game", LogLevel.Information, _folder, new FakeScriptHost());

        Assert.That(
            () => Parallel.For(0, 8, thread =>
            {
                for (int i = 0; i < 50; i++)
                {
                    if (thread == 0)
                    {
                        log.AddFile($"run{i}.log", level: null, maxLines: 100, linesToErase: 10).Unwrap();
                    }
                    else
                    {
                        log.WriteScript(i);
                        log.WriteToFiles(LogLevel.Warning, "file line");
                    }
                }
            }),
            Throws.Nothing);
    }

    // A line after Dispose goes nowhere, so a watcher that writes during shutdown doesn't reach a closed file.
    [Test]
    public void Write_AfterDispose_WritesNothing()
    {
        string path = Path.Combine(_folder, "run.log");
        PluginLog log = new("Game", LogLevel.Information, _folder, new FakeScriptHost());
        log.AddFile("run.log", level: null, maxLines: 100, linesToErase: 10).Unwrap();
        log.Dispose();

        log.Write(LogLevel.Warning, "plugin");
        log.WriteScript("script");
        log.WriteScriptFormat("{0}", ["format"]);
        log.WriteToFiles(LogLevel.Warning, "file");
        log.Dispose();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(File.ReadAllText(path), Is.Empty);
            Assert.That(_trace!.Texts, Is.Empty);
        }
    }

    // An empty game name and a game name of only characters a file can't have still open a file in the folder of the script.
    [TestCase("", ".log")]
    [TestCase("a/b\\c", "a_b_c.log")]
    [TestCase("..", "...log")]
    public void AddFile_WithoutAPathAndAnOddGameName_OpensAFileInTheScriptFolder(string gameName, string fileName)
    {
        using (PluginLog log = new(gameName, LogLevel.Information, _folder, new FakeScriptHost()))
        {
            log.AddFile(path: null, level: null, maxLines: 100, linesToErase: 10).Unwrap();
            log.WriteScript("hp: 5");
        }

        Assert.That(File.ReadAllText(Path.Combine(_folder, fileName)), Does.Contain($"[{gameName}] hp: 5"));
    }

    // An empty path and the script folder itself aren't files.
    [TestCase("")]
    [TestCase(".")]
    public void AddFile_TheScriptFolderAsThePath_Fails(string path)
    {
        using PluginLog log = new("Game", LogLevel.Information, _folder, new FakeScriptHost());

        Assert.That(log.AddFile(path, level: null, maxLines: 100, linesToErase: 10).IsErr, Is.True);
    }

    // A file at the off level opens but never gets a line, also not from WriteToFiles.
    [Test]
    public void AddFile_AtTheOffLevel_WritesNothing()
    {
        string path = Path.Combine(_folder, "run.log");
        using (PluginLog log = new("Game", LogLevel.Trace, _folder, new FakeScriptHost()))
        {
            log.AddFile("run.log", LogLevel.Off, maxLines: 100, linesToErase: 10).Unwrap();

            log.Write(LogLevel.Error, "plugin");
            log.WriteScript("script");
            log.WriteToFiles(LogLevel.Error, "file");
        }

        Assert.That(File.ReadAllText(path), Is.Empty);
    }
}
