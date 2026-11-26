using AslHelp.Logging;
using AslHelp.Plugins.Logging;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.ExceptionServices;
using System.Text;

namespace AslHelp.Plugins.Hosting;

/// <summary>
///     Rewrites the message of a script error in place, so the LiveSplit log shows the frames of the code that threw
///     instead of the frames that LiveSplit and dynamic calls add between that code and the action.
/// </summary>
/// <remarks>
///     Rewrites only an error of the script that created the plugin, because 2 scripts can run in 1 LiveSplit. Writes the
///     new message to the log files of the script too.
/// </remarks>
internal sealed class ScriptExceptionFormatter
{
    // Match the type by name, because the handler sees every exception of LiveSplit and must not load
    // LiveSplit.ScriptableAutoSplit.
    private const string RuntimeExceptionName = "ASLRuntimeException";

    private const string ScriptLinePrefix = "at ASL line ";

    private static readonly string[] _newLines = ["\r\n", "\n"];

    // List the frames between an action and the code it called, which don't show anything about the script.
    private static readonly string[] _plumbing =
    [
        "at CallSite.Target(",
        "at System.Dynamic.UpdateDelegates.UpdateAndExecute",
        "at CompiledScript.Execute(",
    ];

    private readonly IScriptHost _host;
    private readonly PluginLog _log;

    private bool _failed;
    private EventHandler<FirstChanceExceptionEventArgs>? _handler;

    /// <summary>
    ///     Initializes a new instance of the <see cref="ScriptExceptionFormatter"/> class.
    /// </summary>
    /// <param name="host">The host of the script, which tells the modules of its actions apart.</param>
    /// <param name="log">The log whose files get the new message.</param>
    public ScriptExceptionFormatter(IScriptHost host, PluginLog log)
    {
        _host = host;
        _log = log;
    }

    /// <summary>
    ///     Starts to rewrite the errors of the script. A 2nd call does nothing.
    /// </summary>
    /// <remarks>
    ///     Subscribes through a handler with a weak reference to the formatter, so a script without <c>Shutdown()</c> doesn't keep
    ///     the formatter and its log files alive from an event of the whole process.
    /// </remarks>
    public void Install()
    {
        if (_handler is not null)
        {
            return;
        }

        _handler = Weakly(new WeakReference<ScriptExceptionFormatter>(this));
        AppDomain.CurrentDomain.FirstChanceException += _handler;
    }

    /// <summary>
    ///     Stops to rewrite the errors of the script.
    /// </summary>
    public void Uninstall()
    {
        AppDomain.CurrentDomain.FirstChanceException -= _handler;
        _handler = null;
    }

    /// <summary>
    ///     Rewrites the message of an exception when it's an error of the script.
    /// </summary>
    /// <param name="sender">The sender of the event.</param>
    /// <param name="e">The exception.</param>
    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A first chance handler must never throw.")]
    internal void Handle(object? sender, FirstChanceExceptionEventArgs e)
    {
        // Check the type name 1st, because every exception of the process passes through here.
        if (e.Exception.GetType().Name != RuntimeExceptionName)
        {
            return;
        }

        try
        {
            if (RaisedInScript(e.Exception))
            {
                Rewrite(e.Exception);
            }
        }
        catch (Exception ex)
        {
            // Log the 1st failure only, like a field that LiveSplit changed, because every later error fails the same way.
            if (!_failed)
            {
                _failed = true;
                TryLog(ex);
            }
        }
    }

    // Build the handler in a static method, so it captures the weak reference and nothing else.
    private static EventHandler<FirstChanceExceptionEventArgs> Weakly(WeakReference<ScriptExceptionFormatter> formatter)
    {
        return forward;

        // Unsubscribe once the formatter is gone, because nothing else is left to do it.
        void forward(object? sender, FirstChanceExceptionEventArgs e)
        {
            if (formatter.TryGetTarget(out var alive))
            {
                alive.Handle(sender, e);
            }
            else
            {
                AppDomain.CurrentDomain.FirstChanceException -= forward;
            }
        }
    }

    // Keep the frames above the 1st frame of LiveSplit or a dynamic call.
    private static string[] ScriptFrames(string stackTrace)
    {
        List<string> frames = [];

        foreach (string frame in stackTrace.Split(_newLines, StringSplitOptions.None))
        {
            string trimmed = frame.Trim();
            foreach (string plumbing in _plumbing)
            {
                if (trimmed.StartsWith(plumbing, StringComparison.Ordinal))
                {
                    return [.. frames];
                }
            }

            if (trimmed.Length > 0)
            {
                frames.Add(frame.TrimEnd());
            }
        }

        return [.. frames];
    }

    // Put the frames where LiveSplit leaves a blank line before the "at ASL line" lines of every action in the chain.
    private static string Splice(string message, string[] frames)
    {
        string[] lines = message.Split(_newLines, StringSplitOptions.None);

        int tail = Array.FindIndex(lines, static line => line.TrimStart().StartsWith(ScriptLinePrefix, StringComparison.Ordinal));
        if (tail < 0)
        {
            tail = lines.Length;
        }

        int head = tail;
        while (head > 0 && lines[head - 1].Trim().Length == 0)
        {
            head--;
        }

        StringBuilder text = new(message.Length * 2);

        for (int i = 0; i < head; i++)
        {
            _ = text.AppendLine(lines[i]);
        }

        foreach (string frame in frames)
        {
            _ = text.AppendLine(frame);
        }

        if (tail < lines.Length)
        {
            _ = text.AppendLine();

            for (int i = tail; i < lines.Length; i++)
            {
                _ = text.AppendLine(lines[i]);
            }
        }

        return text.ToString().TrimEnd();
    }

    // Check the frames of the exception that LiveSplit wrapped, because each action of a script compiles into its own
    // module.
    private bool RaisedInScript(Exception exception)
    {
        if (exception.InnerException is not { } inner)
        {
            return false;
        }

        foreach (var frame in new StackTrace(inner).GetFrames() ?? [])
        {
            if (frame.GetMethod() is { } method && _host.IsScriptModule(method.Module))
            {
                return true;
            }
        }

        return false;
    }

    [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A first chance handler must never throw.")]
    private void TryLog(Exception exception)
    {
        try
        {
            _log.Write(LogLevel.Debug, "script error not rewritten: " + exception.Message);
        }
        catch
        {
        }
    }

    private void Rewrite(Exception exception)
    {
        if (exception.InnerException?.StackTrace is not { } stackTrace)
        {
            return;
        }

        string[] frames = ScriptFrames(stackTrace);

        // Skip a message that this plugin or another plugin beside it already rewrote.
        if (frames.Length == 0 || exception.Message.Contains(frames[0]))
        {
            return;
        }

        string message = Splice(exception.Message, frames);
        ExceptionFields.SetMessage(exception, message);

        // Write to the files only, because LiveSplit writes the error to its own log right after.
        _log.WriteToFiles(LogLevel.Error, message);
    }
}

/// <summary>
///     Provides the private field of <see cref="Exception"/> that the formatter writes.
/// </summary>
file static class ExceptionFields
{
    /// <summary>
    ///     Gets the setter of the message of an exception.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     The runtime changed the field.
    /// </exception>
    public static Action<Exception, string?> SetMessage => field ??= PrivateField.Setter<Exception, string>("_message");
}
