using AslHelp.Logging;
using AslHelp.Plugins.Hosting;
using AslHelp.Plugins.Logging;
using NUnit.Framework;
using System;
using System.Diagnostics.CodeAnalysis;
using System.IO;

namespace AslHelp.Plugins.Tests.Hosting;

public sealed class ScriptExceptionFormatterTests
{
    // The frames of an error that a script action ran into below its own code, like a method of a plugin.
    private const string InnerStack = """
           at Game.Player.Update()
           at CallSite.Target(Closure , CallSite , Object , Object )
           at System.Dynamic.UpdateDelegates.UpdateAndExecute2[T0,T1,TRet](CallSite site, T0 arg0, T1 arg1)
           at CompiledScript.Execute(LiveSplitState timer, Object old, Object current, Object vars, Process game, Object settings)
        """;

    private const string Justification = "The test only creates the double itself.";

    // The frames of an error that the action threw itself, because LiveSplit compiles the action into Execute.
    private const string PlumbingStack = """
           at CompiledScript.Execute(LiveSplitState timer, Object old, Object current, Object vars, Process game, Object settings)
        """;

    private const string Thrown = """
        Exception thrown: 'System.NullReferenceException' in 'update' method:
        Object reference not set to an instance of an object.

           at ASL line 42 in 'update'
        """;

    private string _folder = "";
    private ScriptExceptionFormatter? _formatter;
    private FakeScriptHost _host = new();
    private PluginLog? _log;
    private TraceRecorder? _trace;

    [SetUp]
    public void SetUp()
    {
        _folder = Path.Combine(Path.GetTempPath(), "AslHelp.Plugins.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_folder);
        _host = new() { ScriptPath = Path.Combine(_folder, "Game.asl") };
        _host.ScriptModules.Add(typeof(ScriptExceptionFormatterTests).Module);
        _log = new("Game", LogLevel.Information, _folder, _host);
        _formatter = new(_host, _log);
        _trace = new();
    }

    [TearDown]
    public void TearDown()
    {
        _trace?.Dispose();
        _log?.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    // The frames of the code that threw go between the error and the script line.
    [Test]
    public void Handle_AnErrorBelowTheAction_SplicesTheFramesOfTheCodeThatThrew()
    {
        var exception = Runtime(Thrown, InnerStack);

        _formatter!.Handle(null, new(exception));

        Assert.That(exception.Message, Is.EqualTo(string.Join(
            Environment.NewLine,
            "Exception thrown: 'System.NullReferenceException' in 'update' method:",
            "Object reference not set to an instance of an object.",
            "   at Game.Player.Update()",
            "",
            "   at ASL line 42 in 'update'")));
    }

    // LiveSplit writes 1 script line per action in the chain, like an action that runs onStart {} inside it.
    [Test]
    public void Handle_AnErrorOfAChainOfActions_KeepsEveryScriptLine()
    {
        var exception = Runtime(Thrown + "\n   at ASL line 7 in 'isLoading'", InnerStack);

        _formatter!.Handle(null, new(exception));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception.Message, Does.Contain("at Game.Player.Update()"));
            Assert.That(exception.Message, Does.EndWith("   at ASL line 42 in 'update'" + Environment.NewLine + "   at ASL line 7 in 'isLoading'"));
        }
    }

    // A 2nd plugin in the same LiveSplit sees the message after the 1st one rewrote it.
    [Test]
    public void Handle_AnErrorRewrittenBefore_LeavesTheMessageAlone()
    {
        var exception = Runtime(Thrown, InnerStack);
        _formatter!.Handle(null, new(exception));
        string once = exception.Message;

        _formatter.Handle(null, new(exception));

        Assert.That(exception.Message, Is.EqualTo(once));
    }

    // The script line already points at the code, because no frames are between the action and the throw.
    [Test]
    public void Handle_AnErrorTheActionThrewItself_LeavesTheMessageAlone()
    {
        var exception = Runtime(Thrown, PlumbingStack);

        _formatter!.Handle(null, new(exception));

        Assert.That(exception.Message, Is.EqualTo(Thrown));
    }

    // 2 scripts can run in 1 LiveSplit, so the error of the other script stays as LiveSplit wrote it.
    [Test]
    public void Handle_AnErrorOfAnotherScript_LeavesTheMessageAlone()
    {
        _host.ScriptModules.Clear();
        var exception = Runtime(Thrown, InnerStack);

        _formatter!.Handle(null, new(exception));

        Assert.That(exception.Message, Is.EqualTo(Thrown));
    }

    [Test]
    public void Handle_AnotherExceptionType_LeavesTheMessageAlone()
    {
        InvalidOperationException exception = new("untouched");

        _formatter!.Handle(null, new(exception));

        Assert.That(exception.Message, Is.EqualTo("untouched"));
    }

    // LiveSplit writes the error to its own log right after, so only the log files get the new message.
    [Test]
    public void Handle_WithALogFile_WritesTheNewMessageToTheFileOnly()
    {
        Assert.That(_log!.AddFile(null, null, 100, 10).IsOk, Is.True);
        _trace!.Lines.Clear();

        _formatter!.Handle(null, new(Runtime(Thrown, InnerStack)));
        _log.Dispose();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(File.ReadAllText(Path.Combine(_folder, "Game.log")), Does.Contain("[fail] [Game] Exception thrown").And.Contain("at Game.Player.Update()"));
            Assert.That(_trace.Texts, Is.Empty);
        }
    }

    // A file at the level off doesn't take an error line.
    [Test]
    public void Handle_WithALogFileAtLevelOff_WritesNothingToIt()
    {
        Assert.That(_log!.AddFile(null, LogLevel.Off, 100, 10).IsOk, Is.True);

        _formatter!.Handle(null, new(Runtime(Thrown, InnerStack)));
        _log.Dispose();

        Assert.That(File.ReadAllText(Path.Combine(_folder, "Game.log")), Is.Empty);
    }

    [Test]
    public void Handle_WithoutALogFile_RewritesTheMessageAndWritesNothing()
    {
        var exception = Runtime(Thrown, InnerStack);

        _formatter!.Handle(null, new(exception));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(exception.Message, Does.Contain("at Game.Player.Update()"));
            Assert.That(_trace!.Texts, Is.Empty);
        }
    }

    // Every error fails the same way after LiveSplit changed a field, so only the 1st failure writes a line.
    [Test]
    public void Handle_WhenTheModuleCheckThrows_LogsTheFirstFailureOnly()
    {
        _host.ScriptModuleError = new InvalidOperationException("no _methods");
        using PluginLog log = new("Game", LogLevel.Debug, _folder, _host);
        ScriptExceptionFormatter formatter = new(_host, log);

        formatter.Handle(null, new(Runtime(Thrown, InnerStack)));
        formatter.Handle(null, new(Runtime(Thrown, InnerStack)));

        Assert.That(_trace!.Texts, Is.EqualTo(["[dbug] [asl-help] script error not rewritten: no _methods"]));
    }

    // Initialize installs the formatter and Shutdown removes it again.
    [Test]
    public void Initialize_ThenShutdown_RewritesTheErrorsInBetween()
    {
        FakePlugin plugin = new(_host);

        plugin.Initialize();
        var during = ThrowAndCatch(Runtime(Thrown, InnerStack));
        plugin.Shutdown();
        var after = ThrowAndCatch(Runtime(Thrown, InnerStack));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(during.Message, Does.Contain("at Game.Player.Update()"));
            Assert.That(after.Message, Is.EqualTo(Thrown));
        }
    }

    // Throw the inner exception once, so its frames point at a method of this module, like the action of a script.
    private static ASLRuntimeException Runtime(string message, string stackTrace)
    {
        return new(message, ThrowAndCatch(new StackedException(stackTrace)));
    }

    private static T ThrowAndCatch<T>(T exception)
        where T : Exception
    {
        try
        {
            throw exception;
        }
        catch (T caught)
        {
            return caught;
        }

        throw new InvalidOperationException();
    }

    // Stand in for the type of LiveSplit, because the formatter matches it by name.
    [SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = Justification)]
    [SuppressMessage("Design", "CA1064:Exceptions should be public", Justification = Justification)]
    private sealed class ASLRuntimeException(string message, Exception inner) : Exception(message, inner);

    // Give the frames of LiveSplit as text, because a test can't run a compiled script action.
    [SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = Justification)]
    [SuppressMessage("Design", "CA1064:Exceptions should be public", Justification = Justification)]
    private sealed class StackedException(string stackTrace) : Exception("inner")
    {
        public override string StackTrace { get; } = stackTrace;
    }
}
