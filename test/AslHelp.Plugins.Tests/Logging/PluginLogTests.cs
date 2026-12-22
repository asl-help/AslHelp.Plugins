using AslHelp.Logging;
using AslHelp.Plugins.Logging;
using NUnit.Framework;
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace AslHelp.Plugins.Tests.Logging;

public sealed class PluginLogTests
{
    private static readonly Regex _timestamp = new(@"^\[\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}\.\d{3}\] ");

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
            Assert.That(lines[0], Does.Match(@"\d\] \[asl-help\] unreal version: 4\.27\.2$"));
            Assert.That(lines[1], Does.Match(@"\d\] \[Game\] hp: 5$"));
            Assert.That(lines[2], Does.Match(@"\d\] \[Game\] file: line$"));
            Assert.That(_trace!.Texts, Is.EqualTo(["[asl-help] unreal version: 4.27.2", "[Game] hp: 5"]));
        }
    }

    // At the information level, only an information line leaves its level out, in the LiveSplit log and in a file.
    [Test]
    public void Write_AtTheInformationLevel_LeavesTheLevelOutOfInformationLinesOnly()
    {
        WriteLines(LogLevel.Information, fileLevel: null);

        string[] expected =
        [
            "[Game] hp: 5",
            "[asl-help] version: 1.0",
            "[warn] [asl-help] file missing: save.txt",
            "[fail] [asl-help] read failed: hp",
        ];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_trace!.Texts, Is.EqualTo(expected));
            Assert.That(FileLines(), Is.EqualTo(expected));
        }
    }

    // At the debug level, every line has its level.
    [Test]
    public void Write_AtTheDebugLevel_WritesTheLevelOfEveryLine()
    {
        WriteLines(LogLevel.Debug, fileLevel: null);

        string[] expected =
        [
            "[info] [Game] hp: 5",
            "[dbug] [asl-help] hash: 1234",
            "[info] [asl-help] version: 1.0",
            "[warn] [asl-help] file missing: save.txt",
            "[fail] [asl-help] read failed: hp",
        ];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_trace!.Texts.Skip(1), Is.EqualTo(expected), "The 1st line is the path of the log file.");
            Assert.That(FileLines().Skip(1), Is.EqualTo(expected), "The 1st line is the path of the log file.");
        }
    }

    // At the trace level, every line has its level and a script line also ends with its action and its line.
    [Test]
    public void Write_AtTheTraceLevel_WritesTheLevelAndTheLocation()
    {
        WriteLines(LogLevel.Trace, fileLevel: null);

        string[] expected =
        [
            "[info] [Game] hp: 5 (update @ Game.asl:42)",
            "[trce] [asl-help] read failed: 0x10",
            "[dbug] [asl-help] hash: 1234",
            "[info] [asl-help] version: 1.0",
            "[warn] [asl-help] file missing: save.txt",
            "[fail] [asl-help] read failed: hp",
        ];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_trace!.Texts.Skip(1), Is.EqualTo(expected), "The 1st line is the path of the log file.");
            Assert.That(FileLines().Skip(1), Is.EqualTo(expected), "The 1st line is the path of the log file.");
        }
    }

    // A line follows the level of each sink, so the LiveSplit log and a file at another level write it in 2 forms.
    [TestCase(LogLevel.Information, LogLevel.Trace, "[Game] hp: 5", "[info] [Game] hp: 5 (update @ Game.asl:42)")]
    [TestCase(LogLevel.Debug, LogLevel.Information, "[info] [Game] hp: 5", "[Game] hp: 5")]
    public void Write_WithAFileAtAnotherLevel_FollowsTheLevelOfEachSink(
        LogLevel level,
        LogLevel fileLevel,
        string traceLine,
        string fileLine)
    {
        WriteLines(level, fileLevel);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_trace!.Texts, Has.One.EqualTo(traceLine));
            Assert.That(FileLines(), Has.One.EqualTo(fileLine));
        }
    }

    // At the warning level, no information line reaches a sink and a warning has its level.
    [Test]
    public void Write_AtTheWarningLevel_WritesOnlyWarningsAndErrorsWithTheirLevel()
    {
        WriteLines(LogLevel.Warning, fileLevel: null);

        string[] expected = ["[warn] [asl-help] file missing: save.txt", "[fail] [asl-help] read failed: hp"];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_trace!.Texts, Is.EqualTo(expected));
            Assert.That(FileLines(), Is.EqualTo(expected));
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

    // Return the lines of the file without their timestamp, which every line of a file starts with.
    private string[] FileLines()
    {
        string[] lines = File.ReadAllLines(Path.Combine(_folder, "run.log"));
        Assert.That(lines, Has.All.Matches<string>(_timestamp.IsMatch));

        return [.. lines.Select(static line => _timestamp.Replace(line, ""))];
    }

    // Write 1 line of the script and 1 line of the plugin per level to the LiveSplit log and to a file.
    private void WriteLines(LogLevel level, LogLevel? fileLevel)
    {
        FakeScriptHost host = new() { CurrentAction = "update", CurrentLine = 42 };

        using PluginLog log = new("Game", level, _folder, host);
        log.AddFile("run.log", fileLevel, maxLines: 100, linesToErase: 10).Unwrap();

        log.WriteScript("hp: 5");
        log.Write(LogLevel.Trace, "read failed: 0x10");
        log.Write(LogLevel.Debug, "hash: 1234");
        log.Write(LogLevel.Information, "version: 1.0");
        log.Write(LogLevel.Warning, "file missing: save.txt");
        log.Write(LogLevel.Error, "read failed: hp");
    }
}
