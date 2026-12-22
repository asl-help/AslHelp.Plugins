using AslHelp.Logging;
using AslHelp.Plugins.Errors;
using AslHelp.Plugins.Hosting;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;

namespace AslHelp.Plugins.Logging;

/// <summary>
///     Writes the log lines of a script under the game name and the lines of the plugin under <c>asl-help</c> to the LiveSplit
///     log and to the log files of the script.
/// </summary>
internal sealed class PluginLog : IDisposable
{
    private const string PluginName = "asl-help";

    private readonly List<(FileSink File, LabeledSink ScriptSink)> _files = [];
    private readonly IScriptHost _host;
    private readonly LogLevel _level;
    private readonly Logger _scriptLogger = new();
    private readonly string _scriptFolder;

    /// <summary>
    ///     Initializes a new instance of the <see cref="PluginLog"/> class.
    /// </summary>
    /// <param name="gameName">The game name in front of every line of the script.</param>
    /// <param name="level">The lowest level of a line in the LiveSplit log and the default level of a log file.</param>
    /// <param name="scriptFolder">The full path of the folder of the script, which every log file has to be in.</param>
    /// <param name="host">The host that reads the action and the line of a script line at the trace level.</param>
    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The trace sink doesn't have anything to dispose.")]
    public PluginLog(string gameName, LogLevel level, string scriptFolder, IScriptHost host)
    {
        _host = host;
        _level = level;
        _scriptFolder = scriptFolder.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

        GameName = gameName;
        AddSink(new TraceSink(level));
    }

    /// <summary>
    ///     Gets the game name in front of every line of the script.
    /// </summary>
    public string GameName { get; }

    /// <summary>
    ///     Gets the logger of the plugin, which writes its lines under <c>asl-help</c>.
    /// </summary>
    /// <remarks>
    ///     An engine plugin passes it to its engine library, so the lines of the library reach the log of the script.
    /// </remarks>
    public Logger PluginLogger { get; } = new();

    /// <summary>
    ///     Opens a log file in the folder of the script. Opening the same file again does nothing.
    /// </summary>
    /// <param name="path">The path of the file relative to the script or <see langword="null"/> for the game name with <c>.log</c>.</param>
    /// <param name="level">The lowest level of a line in the file or <see langword="null"/> for the level of the plugin.</param>
    /// <param name="maxLines">The number of lines the file can have before the oldest lines get erased.</param>
    /// <param name="linesToErase">The number of lines to erase when the file grows past <paramref name="maxLines"/>.</param>
    /// <returns>
    ///     A failure when the file is outside of the folder of the script, the file sink refuses the counts or the file doesn't
    ///     open.
    /// </returns>
    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Dispose disposes the files.")]
    public Result AddFile(string? path, LogLevel? level, int maxLines, int linesToErase)
    {
        path ??= FileName(GameName) + ".log";

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(Path.Combine(_scriptFolder, path));
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
        {
            return LogFileError.NotOpened(path, ex.Message);
        }

        // Compare with the separator at the end, so a folder like scripts2 doesn't pass as scripts.
        if (!fullPath.StartsWith(_scriptFolder, StringComparison.OrdinalIgnoreCase))
        {
            return LogFileError.OutsideScriptFolder(fullPath, _scriptFolder.TrimEnd(Path.DirectorySeparatorChar));
        }

        lock (_files)
        {
            if (_files.Exists(entry => string.Equals(entry.File.Path, fullPath, StringComparison.OrdinalIgnoreCase)))
            {
                return Result.Ok();
            }
        }

        try
        {
            var fileLevel = level ?? _level;
            FileSinkOptions options = new() { Formatter = SinkFormatter.Create(fileLevel, includeTimestamp: true) };

            FileSink file = new(fullPath, fileLevel, maxLines, linesToErase, options);
            var scriptSink = AddSink(file);

            lock (_files)
            {
                _files.Add((file, scriptSink));
            }
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return LogFileError.NotOpened(fullPath, ex.Message);
        }

        Write(LogLevel.Debug, "log file: " + fullPath);

        return Result.Ok();
    }

    /// <summary>
    ///     Closes every log file.
    /// </summary>
    public void Dispose()
    {
        (FileSink File, LabeledSink ScriptSink)[] files;

        // Empty the list 1st, so a write from another thread after this point doesn't reach a closed file.
        lock (_files)
        {
            files = [.. _files];
            _files.Clear();
        }

        PluginLogger.Dispose();
        _scriptLogger.Dispose();

        foreach (var (file, _) in files)
        {
            file.Dispose();
        }
    }

    /// <summary>
    ///     Writes a value as 1 line of the plugin.
    /// </summary>
    /// <param name="level">The level of the line.</param>
    /// <param name="value">The value, formatted with the invariant culture. <see langword="null"/> writes an empty line.</param>
    public void Write(LogLevel level, object? value)
    {
        if (PluginLogger.IsEnabled(level))
        {
            PluginLogger.Log(new LogEvent(level, Convert.ToString(value, CultureInfo.InvariantCulture) ?? "", "", "", 0));
        }
    }

    /// <summary>
    ///     Writes a value as 1 information line of the script.
    /// </summary>
    /// <remarks>
    ///     A sink at the trace level adds the action and the line of the script.
    /// </remarks>
    /// <param name="value">The value as its <see cref="object.ToString"/>. <see langword="null"/> writes an empty line.</param>
    public void WriteScript(object? value)
    {
        if (_scriptLogger.IsEnabled(LogLevel.Information))
        {
            WriteScriptLine(value?.ToString() ?? "");
        }
    }

    /// <summary>
    ///     Writes a formatted information line of the script.
    /// </summary>
    /// <param name="format">The composite format string.</param>
    /// <param name="args">The values to format with the invariant culture.</param>
    /// <exception cref="FormatException">
    ///     <paramref name="format"/> isn't a valid composite format string for <paramref name="args"/>.
    /// </exception>
    public void WriteScriptFormat(string format, object?[] args)
    {
        if (_scriptLogger.IsEnabled(LogLevel.Information))
        {
            WriteScriptLine(string.Format(CultureInfo.InvariantCulture, format, args));
        }
    }

    /// <summary>
    ///     Writes a line of the script to the log files only.
    /// </summary>
    /// <remarks>
    ///     Works on any thread.
    /// </remarks>
    /// <param name="level">The level of the line.</param>
    /// <param name="message">The line.</param>
    public void WriteToFiles(LogLevel level, string message)
    {
        LogEvent line = new(level, message, "", "", 0);

        lock (_files)
        {
            foreach (var (_, scriptSink) in _files)
            {
                if (level >= scriptSink.MinimumLevel)
                {
                    scriptSink.Write(line);
                }
            }
        }
    }

    // Swap the characters a file name can't have for an underscore, like the colon of "Game: Part 2".
    private static string FileName(string gameName)
    {
        foreach (char invalid in Path.GetInvalidFileNameChars())
        {
            gameName = gameName.Replace(invalid, '_');
        }

        return gameName;
    }

    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The loggers dispose the labeled sinks.")]
    private LabeledSink AddSink(ILogSink sink)
    {
        LabeledSink scriptSink = new(GameName, sink);

        PluginLogger.AddSink(new LabeledSink(PluginName, sink));
        _scriptLogger.AddSink(scriptSink);

        return scriptSink;
    }

    private void WriteScriptLine(string message)
    {
        // Read the call site only for a sink that writes it, because it costs a stack trace with line numbers.
        if (!_scriptLogger.IsEnabled(LogLevel.Trace))
        {
            _scriptLogger.Log(new LogEvent(LogLevel.Information, message, "", "", 0));

            return;
        }

        var site = _host.CallSite;
        _scriptLogger.Log(new LogEvent(LogLevel.Information, message, site.Action, _host.ScriptPath, site.Line));
    }
}
