using AslHelp.Logging;
using AslHelp.Plugins.Logging;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;

namespace AslHelp.Plugins.Tests;

public sealed class PluginBaseLogTests
{
    private string _folder = "";
    private FakeScriptHost _host = new();
    private FakePlugin? _plugin;
    private TraceRecorder? _trace;

    [SetUp]
    public void SetUp()
    {
        _folder = Path.Combine(Path.GetTempPath(), "AslHelp.Plugins.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_folder, "scripts"));
        _host = new() { ScriptPath = Path.Combine(_folder, "scripts", "Game.asl") };
        _plugin = new(_host);
        _trace = new();
    }

    // Shutdown first, because a file sink keeps its file open.
    [TearDown]
    public void TearDown()
    {
        _plugin?.Shutdown();
        _trace?.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    // A script calls vars.Log and vars.LogFormat through dynamic and passes the LogFormat arguments one by one.
    [Test]
    public void Initialize_InStartup_SetsLogAndLogFormatOnVars()
    {
        _plugin!.Initialize();
        dynamic log = _host.Vars["Log"]!;
        dynamic logFormat = _host.Vars["LogFormat"]!;

        log("hp: 5");
        logFormat("hp: {0}, mp: {1}", 6, 1.5);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_host.Vars["LogFormat"], Is.InstanceOf<LogFormatWriter>());
            Assert.That(_trace!.Lines, Is.EqualTo(
            [
                (TraceEventType.Information, "[info] [Game] hp: 5"),
                (TraceEventType.Information, "[info] [Game] hp: 6, mp: 1.5"),
            ]));
        }
    }

    // A script line is an information line, so a warning level hides it.
    [TestCase("warning", false)]
    [TestCase("information", true)]
    public void Log_AtALogLevel_WritesOnlyUpToInformation(string level, bool written)
    {
        _plugin!.Initialize(new { logLevel = level });

        _plugin.Log("hp: 5");

        Assert.That(_trace!.Lines, Has.Count.EqualTo(written ? 1 : 0));
    }

    // An engine plugin writes a warning through the protected Log, so it reaches the trace and the log file at that level
    // under asl-help and not under the game name.
    [Test]
    public void Log_WithALevel_WritesTheLineAtThatLevel()
    {
        _plugin!.Initialize(new { logLevel = "warning", logFiles = new[] { new { path = "run.log" } } });

        _plugin.LogAt(LogLevel.Information, "hidden");
        _plugin.LogAt(LogLevel.Warning, "engine warning: guessed");
        _plugin.Shutdown();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_trace!.Lines, Is.EqualTo([(TraceEventType.Warning, "[warn] [asl-help] engine warning: guessed")]));
            Assert.That(
                File.ReadAllText(Path.Combine(_folder, "scripts", "run.log")),
                Does.Contain("[warn] [asl-help] engine warning: guessed").And.Not.Contain("hidden"));
        }
    }

    // The memory of the game logs through the logger of the plugin, so a failed read shows up under asl-help at the trace level.
    [Test]
    public void Memory_AFailedReadAtTheTraceLevel_LogsTheReadUnderAslHelp()
    {
        using var game = Process.GetCurrentProcess();
        _host.Game = game;
        _plugin!.Initialize(new { logLevel = "trace" });

        bool read = _plugin.Memory.TryRead(out int _, new IntPtr(0x10));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(read, Is.False);
            Assert.That(_trace!.Texts, Has.One.StartsWith("[trce] [asl-help] read failed: Couldn't read 4 bytes at 0x10"));
        }
    }

    // off silences the trace sink.
    [Test]
    public void Log_WithLogLevelOff_WritesNothing()
    {
        _plugin!.Initialize(new { logLevel = "off" });

        _plugin.Log("hp: 5");

        Assert.That(_trace!.Lines, Is.Empty);
    }

    // The log needs the game name and the level of the options.
    [Test]
    public void Log_BeforeInitialize_ThrowsWithInitialize()
    {
        Assert.That(() => _plugin!.Log("hp: 5"), Throws.InvalidOperationException.With.Message.Contains("Initialize()"));
    }

    // A relative path resolves beside the script and Shutdown flushes the file.
    [Test]
    public void LogToFile_WithARelativePath_WritesBesideTheScript()
    {
        _plugin!.Initialize();

        _plugin.LogToFile("run.log");
        _plugin.Log("hp: 5");
        _plugin.Shutdown();

        Assert.That(File.ReadAllText(Path.Combine(_folder, "scripts", "run.log")), Does.Contain("[info] [Game] hp: 5"));
    }

    // The default file is the game name with .log.
    [Test]
    public void LogToFile_WithoutAPath_UsesTheGameName()
    {
        _plugin!.Initialize(new { gameName = "Live" });

        _plugin.LogToFile();
        _plugin.Log("hp: 5");
        _plugin.Shutdown();

        Assert.That(File.ReadAllText(Path.Combine(_folder, "scripts", "Live.log")), Does.Contain("[info] [Live] hp: 5"));
    }

    // A script can't write files outside its folder, also not into a folder that starts with the same name.
    [TestCase("../run.log")]
    [TestCase("../scripts2/run.log")]
    [TestCase("C:/Windows/run.log")]
    public void LogToFile_OutsideTheScriptFolder_ThrowsWithThePathAndTheFolder(string path)
    {
        _plugin!.Initialize();
        string folder = Path.Combine(_folder, "scripts");

        Assert.That(
            () => _plugin.LogToFile(path),
            Throws.InvalidOperationException.With.Message.Contains(Path.GetFullPath(Path.Combine(folder, path))).And.Message.Contains(folder));
        Assert.That(Directory.GetFiles(_folder, "*", SearchOption.AllDirectories), Is.Empty);
    }

    // Another spelling of the same file doesn't open a 2nd sink, so each line appears once.
    [Test]
    public void LogToFile_TheSameFileTwice_OpensItOnce()
    {
        _plugin!.Initialize();

        _plugin.LogToFile("run.log");
        _plugin.LogToFile("./RUN.log");
        _plugin.Log("hp: 5");
        _plugin.Shutdown();

        Assert.That(File.ReadAllLines(Path.Combine(_folder, "scripts", "run.log")), Has.Length.EqualTo(1));
    }

    // The 11th line goes past 10 and erases the oldest 4.
    [Test]
    public void LogToFile_PastMaxLines_ErasesTheOldestLines()
    {
        _plugin!.Initialize();

        _plugin.LogToFile("run.log", maxLines: 10, linesToErase: 4);
        for (int i = 1; i <= 11; i++)
        {
            _plugin.Log(i);
        }

        _plugin.Shutdown();
        string[] lines = File.ReadAllLines(Path.Combine(_folder, "scripts", "run.log"));

        Assert.That(lines.Select(static line => line.Split(' ').Last()), Is.EqualTo(["5", "6", "7", "8", "9", "10", "11"]));
    }

    // The counts fail in the call, not on the writer thread of the file.
    [Test]
    public void LogToFile_WithLinesToEraseAboveMaxLines_ThrowsWithBothValues()
    {
        _plugin!.Initialize();

        Assert.That(
            () => _plugin.LogToFile("run.log", maxLines: 10, linesToErase: 20),
            Throws.InvalidOperationException.With.Message.Contains("10").And.Message.Contains("20"));
    }

    // The option gets the same folder check and a failure on the 2nd file closes the 1st.
    [Test]
    public void Initialize_WithLogFilesOutsideTheScriptFolder_ThrowsAndOpensNothing()
    {
        Assert.That(
            () => _plugin!.Initialize(new { logFiles = new[] { new { path = "run.log" }, new { path = "../run.log" } } }),
            Throws.InvalidOperationException.With.Message.Contains(Path.Combine(_folder, "run.log")));

        File.Delete(Path.Combine(_folder, "scripts", "run.log"));
        Assert.That(Directory.GetFiles(_folder, "*", SearchOption.AllDirectories), Is.Empty);
    }

    // A game name can have a colon, which a file name can't, so the default file swaps it for an underscore.
    [Test]
    public void LogToFile_WithAColonInTheGameName_WritesTheDefaultFile()
    {
        _plugin!.Initialize(new { gameName = "Live: Part 2" });

        _plugin.LogToFile();
        _plugin.Log("hp: 5");
        _plugin.Shutdown();

        Assert.That(File.ReadAllText(Path.Combine(_folder, "scripts", "Live_ Part 2.log")), Does.Contain("[info] [Live: Part 2] hp: 5"));
    }

    // A path Windows can't have fails in the call with the path, not with an exception of Path.
    [TestCase("run|1.log")]
    [TestCase("run:1.log")]
    public void LogToFile_WithAnInvalidPath_ThrowsWithThePath(string path)
    {
        _plugin!.Initialize();

        Assert.That(() => _plugin.LogToFile(path), Throws.InvalidOperationException.With.Message.Contains(path));
    }

    // The script folder itself and any folder in it aren't files, so the call fails instead of logging nowhere.
    [TestCase("")]
    [TestCase("logs")]
    public void LogToFile_WithAFolder_ThrowsWithThePath(string path)
    {
        Directory.CreateDirectory(Path.Combine(_folder, "scripts", "logs"));
        _plugin!.Initialize();

        Assert.That(
            () => _plugin.LogToFile(path),
            Throws.InvalidOperationException.With.Message.Contains(Path.Combine(_folder, "scripts", path).TrimEnd('\\')));
    }

    // A read-only file can't take lines, so the call fails instead of logging nowhere.
    [Test]
    public void LogToFile_WithAReadOnlyFile_ThrowsWithThePath()
    {
        string path = Path.Combine(_folder, "scripts", "run.log");
        File.WriteAllText(path, "");
        File.SetAttributes(path, FileAttributes.ReadOnly);
        _plugin!.Initialize();

        try
        {
            Assert.That(() => _plugin.LogToFile("run.log"), Throws.InvalidOperationException.With.Message.Contains(path));
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }
    }

    // A missing subfolder of the script folder gets created.
    [Test]
    public void LogToFile_IntoAMissingSubfolder_CreatesIt()
    {
        _plugin!.Initialize();

        _plugin.LogToFile("logs/run.log");
        _plugin.Log("hp: 5");
        _plugin.Shutdown();

        Assert.That(File.ReadAllText(Path.Combine(_folder, "scripts", "logs", "run.log")), Does.Contain("hp: 5"));
    }

    // The message lists the levels, so the author can pick 1.
    [Test]
    public void LogToFile_WithAnUnknownLevel_ThrowsWithTheLevels()
    {
        _plugin!.Initialize();

        Assert.That(
            () => _plugin.LogToFile("run.log", logLevel: "loud"),
            Throws.InvalidOperationException.With.Message.Contains("loud").And.Message.Contains("debug"));
        Assert.That(Directory.GetFiles(_folder, "*", SearchOption.AllDirectories), Is.Empty);
    }

    // A file with a lower level gets the line even though the LiveSplit log hides it.
    [Test]
    public void LogToFile_WithALowerLevelThanThePlugin_WritesOnlyToTheFile()
    {
        _plugin!.Initialize(new { logLevel = "warning" });

        _plugin.LogToFile("run.log", logLevel: "debug");
        _plugin.Log("hp: 5");
        _plugin.Shutdown();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_trace!.Texts, Is.Empty);
            Assert.That(File.ReadAllText(Path.Combine(_folder, "scripts", "run.log")), Does.Contain("[info] [Game] hp: 5"));
        }
    }

    // The event log listener of a Debug LiveSplit throws on warnings, because the build doesn't register the event source.
    // The warning still reaches the log file and the call doesn't throw.
    [Test]
    public void WatchFile_WithATraceListenerThatThrowsOnWarnings_WritesTheWarningToTheFile()
    {
        _plugin!.Initialize(new { logFiles = new[] { new { path = "run.log" } } });
        using ThrowingListener listener = new();

        _plugin.WatchFile("missing.log");
        _plugin.Shutdown();

        Assert.That(File.ReadAllText(Path.Combine(_folder, "scripts", "run.log")), Does.Contain("[warn] [asl-help] file missing: "));
    }

    // The lines of an earlier script load count toward maxLines.
    [Test]
    public void LogToFile_OverAnOlderFile_CountsItsLines()
    {
        string path = Path.Combine(_folder, "scripts", "run.log");
        File.WriteAllLines(path, [.. Enumerable.Range(1, 8).Select(static i => "old " + i)]);
        _plugin!.Initialize();

        _plugin.LogToFile("run.log", maxLines: 10, linesToErase: 4);
        for (int i = 1; i <= 3; i++)
        {
            _plugin.Log(i);
        }

        _plugin.Shutdown();

        Assert.That(File.ReadAllLines(path).Select(static line => line.Split(' ').Last()), Is.EqualTo(["5", "6", "7", "8", "1", "2", "3"]));
    }

    // A file name and a line outside of ASCII reach the file as UTF-8.
    [Test]
    public void LogToFile_WithAUnicodePathAndLine_KeepsBoth()
    {
        _plugin!.Initialize();

        _plugin.LogToFile("läufe 日本.log");
        _plugin.Log("boss: ü 日本");
        _plugin.Shutdown();

        Assert.That(File.ReadAllText(Path.Combine(_folder, "scripts", "läufe 日本.log")), Does.Contain("[info] [Game] boss: ü 日本"));
    }

    // A 1 MB line reaches the file in 1 piece.
    [Test]
    public void Log_AHugeValue_ReachesTheFileWhole()
    {
        string value = new('x', 1 << 20);
        _plugin!.Initialize();

        _plugin.LogToFile("run.log");
        _plugin.Log(value);
        _plugin.Shutdown();

        Assert.That(File.ReadAllLines(Path.Combine(_folder, "scripts", "run.log")).Single(), Does.EndWith(" " + value));
    }

    // A null value is an empty line, like print("") of a script. A line of the plugin does the same.
    [Test]
    public void Log_WithNull_WritesAnEmptyLine()
    {
        _plugin!.Initialize();

        _plugin.Log(null);
        _plugin.LogAt(LogLevel.Warning, null);

        Assert.That(_trace!.Texts, Is.EqualTo(["[info] [Game] ", "[warn] [asl-help] "]));
    }

    // A call from outside of an action, like a thread the script started, doesn't have a line.
    [Test]
    public void Log_AtTheTraceLevelOutsideOfAnAction_EndsWithUnknownAndTheScript()
    {
        _plugin!.Initialize(new { logLevel = "trace" });
        _host.CurrentAction = "unknown";

        _plugin.Log("hp: 5");

        Assert.That(_trace!.Texts, Is.EqualTo(["[info] [Game] hp: 5 (unknown @ Game.asl)"]));
    }

    // At the trace level a line of the script ends with the action and the line of the script. A line of the plugin doesn't.
    [Test]
    public void Log_AtTheTraceLevel_EndsWithTheActionAndTheLineOfTheScript()
    {
        _plugin!.Initialize(new { logLevel = "trace" });
        _host.CurrentAction = "update";
        _host.CurrentLine = 42;

        _plugin.Log("hp: 5");
        _plugin.LogFormat("hp: {0}", 6);
        _plugin.LogAt(LogLevel.Warning, "engine warning: guessed");

        Assert.That(_trace!.Texts, Is.EqualTo(
        [
            "[info] [Game] hp: 5 (update @ Game.asl:42)",
            "[info] [Game] hp: 6 (update @ Game.asl:42)",
            "[warn] [asl-help] engine warning: guessed",
        ]));
    }

    // A log file at the trace level gets the place too, while the LiveSplit log at its own level stays plain.
    [Test]
    public void Log_WithALogFileAtTheTraceLevel_WritesThePlaceToTheFileOnly()
    {
        _plugin!.Initialize();
        _host.CurrentAction = "split";
        _host.CurrentLine = 7;

        _plugin.LogToFile("run.log", "trace");
        _plugin.Log("hp: 5");
        _plugin.Shutdown();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_trace!.Texts, Is.EqualTo(["[info] [Game] hp: 5"]));
            Assert.That(
                File.ReadAllText(Path.Combine(_folder, "scripts", "run.log")),
                Does.Contain("[info] [Game] hp: 5 (split @ Game.asl:7)"));
        }
    }

    // The place costs a stack trace with line numbers, so a log without a trace sink doesn't read it.
    [Test]
    public void Log_BelowTheTraceLevel_DoesntReadThePlace()
    {
        _plugin!.Initialize(new { logLevel = "debug" });

        _plugin.Log("hp: 5");

        Assert.That(_host.CallSiteReads, Is.Zero);
    }

    // A German Windows writes 1,5 for Log, like print(value.ToString()) of a script. LogFormat formats with the invariant
    // culture.
    [Test]
    public void Log_UnderAGermanCulture_WritesTheValueLikeToString()
    {
        var culture = CultureInfo.CurrentCulture;
        _plugin!.Initialize();

        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            _plugin.Log(1.5);
            _plugin.LogFormat("mp: {0}", 2.5);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }

        Assert.That(_trace!.Texts, Is.EqualTo(["[info] [Game] 1,5", "[info] [Game] mp: 2.5"]));
    }

    // vars.LogFormat with only a format binds the empty params array through dynamic.
    [Test]
    public void VarsLogFormat_WithOnlyAFormat_WritesTheFormat()
    {
        _plugin!.Initialize();
        dynamic logFormat = _host.Vars["LogFormat"]!;

        logFormat("start");

        Assert.That(_trace!.Texts, Is.EqualTo(["[info] [Game] start"]));
    }

    // A script that passes a single null value passes it as the params array, so a null array is an empty one.
    [Test]
    public void LogFormat_WithANullArray_WritesTheFormat()
    {
        _plugin!.Initialize();
        dynamic logFormat = _host.Vars["LogFormat"]!;

        _plugin.LogFormat("start", null);
        logFormat("split", null);

        Assert.That(_trace!.Texts, Is.EqualTo(["[info] [Game] start", "[info] [Game] split"]));
    }

    // A placeholder past the arguments is a mistake in the script, so the call throws.
    [Test]
    public void LogFormat_WithAPlaceholderPastTheArguments_ThrowsFormatException()
    {
        _plugin!.Initialize();

        Assert.That(() => _plugin.LogFormat("hp: {1}", 5), Throws.TypeOf<FormatException>());
    }

    // A failed settings option after the log files closes them and leaves vars alone.
    [Test]
    public void Initialize_WithABadSettingAfterALogFile_ReleasesTheFile()
    {
        var options = new
        {
            logFiles = new[] { new { path = "run.log" } },
            settings = new Dictionary<string, object> { { "a", new { children = new Dictionary<string, object> { { "a", new { } } } } } },
        };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => _plugin!.Initialize(options), Throws.InvalidOperationException.With.Message.Contains("Setting a"));
            Assert.That(_host.Vars, Is.Empty);
            Assert.That(_host.Settings, Is.Empty);
            Assert.That(() => File.Delete(Path.Combine(_folder, "scripts", "run.log")), Throws.Nothing);
        }
    }

    // LiveSplit throws on a missing member while it adds a setting and the opened file still closes.
    [Test]
    public void Initialize_WhenLiveSplitThrowsOnASetting_ReleasesTheFile()
    {
        _host.SettingError = new InvalidOperationException("Can't find ASLSettings.AddSetting in LiveSplit.");
        var options = new
        {
            logFiles = new[] { new { path = "run.log" } },
            settings = new Dictionary<string, object> { { "boss", new { } } },
        };

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => _plugin!.Initialize(options), Throws.InvalidOperationException.With.Message.Contains("AddSetting"));
            Assert.That(_host.Vars, Is.Empty);
            Assert.That(() => File.Delete(Path.Combine(_folder, "scripts", "run.log")), Throws.Nothing);
        }
    }

    // A log file after Shutdown would never close, so the call throws and opens nothing.
    [Test]
    public void LogToFile_AfterShutdown_ThrowsWithShutdown()
    {
        _plugin!.Initialize();
        _plugin.Shutdown();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(() => _plugin.LogToFile("run.log"), Throws.InvalidOperationException.With.Message.Contains("shutdown {}"));
            Assert.That(Directory.GetFiles(_folder, "*", SearchOption.AllDirectories), Is.Empty);
        }
    }

    // Shutdown closes the file, so it can be deleted at once.
    [Test]
    public void Shutdown_WithALogFile_ReleasesTheFile()
    {
        string path = Path.Combine(_folder, "scripts", "run.log");
        _plugin!.Initialize(new { logFiles = new[] { new { path = "run.log" } } });

        _plugin.Shutdown();

        Assert.That(() => File.Delete(path), Throws.Nothing);
    }
}

// Throw on warnings and errors like the EventLogTraceListener of LiveSplit when the event source isn't registered.
file sealed class ThrowingListener : TraceListener
{
    public ThrowingListener()
    {
        Filter = new EventTypeFilter(SourceLevels.Warning);
        Trace.Listeners.Add(this);
    }

    public override void TraceEvent(TraceEventCache? eventCache, string source, TraceEventType eventType, int id, string? message)
    {
        if (Filter.ShouldTrace(eventCache, source, eventType, id, message, null, null, null))
        {
            throw new InvalidOperationException("The source 'LiveSplit' isn't registered.");
        }
    }

    public override void Write(string? message)
    {
    }

    public override void WriteLine(string? message)
    {
    }

    protected override void Dispose(bool disposing)
    {
        Trace.Listeners.Remove(this);
        base.Dispose(disposing);
    }
}
