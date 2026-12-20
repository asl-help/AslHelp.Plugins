using AslHelp.Logging;
using AslHelp.Memory.Remote;
using AslHelp.Options;
using AslHelp.Plugins.Errors;
using AslHelp.Plugins.Hosting;
using AslHelp.Plugins.Logging;
using AslHelp.Plugins.Options;
using AslHelp.Plugins.Settings;
using AslHelp.Plugins.Timing;
using AslHelp.Plugins.Versions;
using AslHelp.Plugins.Watching;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.IO;

namespace AslHelp.Plugins;

/// <summary>
///     Provides the lifecycle, the options, the log, the settings, the timer, the watchers, the memory and the version of
///     the game that every engine plugin of a LiveSplit script shares.
/// </summary>
/// <remarks>
///     An engine plugin derives from this class and defines the entry type <c>Plugin</c> in the global namespace, which a script
///     creates with <c>Assembly.Load(File.ReadAllBytes(path)).CreateInstance("Plugin")</c> from the merged plugin file.
///     The class isn't thread-safe, because LiveSplit runs every action of a script on 1 thread.
/// </remarks>
[SuppressMessage(
    "Design",
    "CA1001:Types that own disposable fields should be disposable",
    Justification = "Shutdown closes the memory and the log files.")]
public abstract partial class PluginBase
{
    private readonly List<FileWatcher> _fileWatchers = [];
    private readonly OptionsPart<PluginOptions> _options;
    private readonly OptionsParts _parts = new();
    private readonly IScriptHost _scriptHost;
    private readonly SettingsBuilder _settings;
    private readonly TickCounter _ticks = new();

    private TimingAlerts? _alerts;
    private Process? _clearedGame;
    private ScriptExceptionFormatter? _formatter;
    private bool _initialized;
    private PluginLog? _log;
    private PluginMemory? _memory;
    private GameError? _openError;
    private Process? _process;
    private string? _scriptFolder;
    private bool _shutDown;
    private GameVersions? _versions;
    private WatcherRegistry? _watchers;

    // Add the handler before a method that uses a type of LiveSplit.ScriptableAutoSplit compiles, because the JIT loads that
    // assembly then.
    static PluginBase()
    {
        ComponentAssemblies.Register();
    }

    /// <summary>
    ///     Initializes a new instance of the <see cref="PluginBase"/> class.
    /// </summary>
    /// <param name="scriptHost">The script runtime the plugin runs in.</param>
    internal PluginBase(IScriptHost scriptHost)
    {
        _scriptHost = scriptHost;
        _settings = new(scriptHost);
        Timer = new(scriptHost);
        _options = AddOptions<PluginOptions>();
    }

    /// <summary>
    ///     Initializes a new instance of the <see cref="PluginBase"/> class for the LiveSplit script that creates it.
    /// </summary>
    protected PluginBase()
        : this(new LiveSplitScriptHost())
    {
    }

    /// <summary>
    ///     Gets or sets the game process the script reads.
    /// </summary>
    /// <remarks>
    ///     Set it to <see langword="null"/> to make LiveSplit look for the process again and run <c>init {}</c> again, for a
    ///     launcher with the name of the game.
    ///     The plugin reads <see langword="null"/> at once and LiveSplit gets it on the next <see cref="Update"/>, because
    ///     LiveSplit still reads the process after <c>init {}</c> returns.
    ///     Return from the action right after the set, because the engine throws until LiveSplit connects again.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet or <see cref="Shutdown"/> already ran.
    /// </exception>
    public Process? Game
    {
        get
        {
            ThrowIfNotReady();

            return ScriptGame();
        }
        set
        {
            ThrowIfNotReady();

            if (value is null)
            {
                _clearedGame = _scriptHost.Game;
                return;
            }

            _clearedGame = null;
            _scriptHost.Game = value;
        }
    }

    /// <summary>
    ///     Gets the reads, the modules and the signature scans of the game process.
    /// </summary>
    /// <remarks>
    ///     Returns the same memory until the game process changes.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet, <see cref="Shutdown"/> already ran, LiveSplit isn't connected to a game or
    ///     the game process doesn't open.
    /// </exception>
    public PluginMemory Memory => Connect().Unwrap();

    /// <summary>
    ///     Gets the builder that adds settings to the settings of the script in <c>startup {}</c>.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet.
    /// </exception>
    public SettingsBuilder Settings
    {
        get
        {
            ThrowIfNotInitialized();

            return _settings;
        }
    }

    /// <summary>
    ///     Gets the LiveSplit timer.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet.
    /// </exception>
    public PluginTimer Timer
    {
        get
        {
            ThrowIfNotInitialized();

            return field;
        }
    }

    /// <summary>
    ///     Gets the watchers of the script by name, which <see cref="Update"/> updates.
    /// </summary>
    /// <remarks>
    ///     The registry takes a chain, any <c>IWatcherSource</c> or a watcher of LiveSplit and returns LiveSplit watchers.
    ///     The watchers belong to 1 game process, so <c>init {}</c> registers them again for the next process.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet or <see cref="Shutdown"/> already ran.
    /// </exception>
    public WatcherRegistry Watchers
    {
        get
        {
            ThrowIfNotReady();

            // Sync first, so a process that changed without exit {} clears its watchers before init {} registers new ones.
            Sync();

            return _watchers!;
        }
    }

    /// <summary>
    ///     Gets the logger that writes lines under <c>asl-help</c>, for the engine library of an engine plugin.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet.
    /// </exception>
    protected Logger Logger
    {
        get
        {
            ThrowIfNotInitialized();

            return _log!.PluginLogger;
        }
    }

    /// <summary>
    ///     Gets the full path of the folder of the script, which relative paths of the options start in.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet.
    /// </exception>
    protected string ScriptFolder => _scriptFolder ?? throw new InvalidOperationException(SR.NotInitialized);

    /// <summary>
    ///     Initializes the plugin with the default options. Call it once, in <c>startup {}</c>.
    /// </summary>
    /// <remarks>
    ///     Also sets <c>vars.Log</c> and <c>vars.LogFormat</c> of the script, which write a line like <see cref="Log(object?)"/> and
    ///     <see cref="LogFormat"/> do.
    /// </remarks>
    /// <returns>
    ///     The plugin.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     The call isn't in <c>startup {}</c>, <see cref="Initialize()"/> already ran or the plugin doesn't run in a LiveSplit
    ///     script.
    /// </exception>
    public PluginBase Initialize()
    {
        return Initialize(_parts.ReadDefaults);
    }

    /// <summary>
    ///     Initializes the plugin with the options of a file. Call it once, in <c>startup {}</c>.
    /// </summary>
    /// <remarks>
    ///     The file is JSON with comments and trailing commas. The plugin skips its <c>$schema</c> key and fails on any other
    ///     unknown key. Also sets <c>vars.Log</c> and <c>vars.LogFormat</c> of the script.
    /// </remarks>
    /// <param name="optionsPath">The path of the file, relative to the folder of the script.</param>
    /// <returns>
    ///     The plugin.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="optionsPath"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The call isn't in <c>startup {}</c>, <see cref="Initialize()"/> already ran, the plugin doesn't run in a LiveSplit
    ///     script, the file doesn't exist or has invalid options or a log file doesn't open.
    /// </exception>
    public PluginBase Initialize(string optionsPath)
    {
        ArgumentNullException.ThrowIfNull(optionsPath);

        return Initialize(() => _parts.ReadFile(ScriptFolder, optionsPath));
    }

    /// <summary>
    ///     Initializes the plugin with the options in the properties of an object. Call it once, in <c>startup {}</c>.
    /// </summary>
    /// <remarks>
    ///     A script passes an anonymous object with the keys of the options file, like <c>new { gameName = "Game" }</c>.
    ///     Its members match the keys in any letter case, like <c>GameName</c>, but a setting id keeps its case.
    ///     A lambda doesn't work, because a script calls the plugin through <see langword="dynamic"/>.
    ///     Also sets <c>vars.Log</c> and <c>vars.LogFormat</c> of the script.
    /// </remarks>
    /// <param name="options">The object.</param>
    /// <returns>
    ///     The plugin.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="options"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The call isn't in <c>startup {}</c>, <see cref="Initialize()"/> already ran, the plugin doesn't run in a LiveSplit
    ///     script, the object has invalid options or a log file doesn't open.
    /// </exception>
    public PluginBase Initialize(object options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return Initialize(() => _parts.ReadObject(options));
    }

    /// <summary>
    ///     Shows a question that switches the timer to game time on yes, once per script load.
    /// </summary>
    /// <remarks>
    ///     Doesn't show the question when the timer already uses game time.
    /// </remarks>
    /// <param name="message">The question or <see langword="null"/> for the default question with the game name.</param>
    /// <returns>
    ///     The plugin.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet.
    /// </exception>
    public PluginBase AlertGameTime(string? message = null)
    {
        ThrowIfNotInitialized();

        _alerts!.AlertGameTime(message ?? SR.FormatAlertGameTime(_log!.GameName), SR.FormatAlertCaption(_log!.GameName));

        return this;
    }

    /// <summary>
    ///     Shows a question that switches the timer to game time on yes for a script that removes loads, once per script
    ///     load.
    /// </summary>
    /// <remarks>
    ///     Doesn't show the question when the timer already uses game time.
    /// </remarks>
    /// <param name="message">The question or <see langword="null"/> for the default question with the game name.</param>
    /// <returns>
    ///     The plugin.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet.
    /// </exception>
    public PluginBase AlertLoadless(string? message = null)
    {
        ThrowIfNotInitialized();

        _alerts!.AlertLoadless(message ?? SR.FormatAlertLoadless(_log!.GameName), SR.FormatAlertCaption(_log!.GameName));

        return this;
    }

    /// <summary>
    ///     Shows a question that switches the timer to real time on yes, once per script load.
    /// </summary>
    /// <remarks>
    ///     Doesn't show the question when the timer already uses real time.
    /// </remarks>
    /// <param name="message">The question or <see langword="null"/> for the default question with the game name.</param>
    /// <returns>
    ///     The plugin.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet.
    /// </exception>
    public PluginBase AlertRealTime(string? message = null)
    {
        ThrowIfNotInitialized();

        _alerts!.AlertRealTime(message ?? SR.FormatAlertRealTime(_log!.GameName), SR.FormatAlertCaption(_log!.GameName));

        return this;
    }

    /// <summary>
    ///     Writes a value as 1 information line under the game name.
    /// </summary>
    /// <remarks>
    ///     With the <c>logLevel</c> option or a log file at <c>trace</c>, the line ends with the action and the line of the
    ///     script, like <c>(update @ Game.asl:42)</c>.
    /// </remarks>
    /// <param name="value">The value as its <see cref="object.ToString"/>. <see langword="null"/> writes an empty line.</param>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet.
    /// </exception>
    public void Log(object? value)
    {
        ThrowIfNotInitialized();

        _log!.WriteScript(value);
    }

    /// <summary>
    ///     Writes a formatted information line under the game name.
    /// </summary>
    /// <param name="format">The composite format string, like <c>"hp: {0}"</c>.</param>
    /// <param name="args">
    ///     The values to format with the invariant culture. A <see langword="null"/> array is an empty one, because a script
    ///     that passes a single <see langword="null"/> value passes it as the array.
    /// </param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="format"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="FormatException">
    ///     <paramref name="format"/> isn't a valid composite format string for <paramref name="args"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet.
    /// </exception>
    public void LogFormat(string format, params object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(format);
        ThrowIfNotInitialized();

        _log!.WriteScriptFormat(format, args ?? []);
    }

    /// <summary>
    ///     Writes the log lines to a file in the folder of the script too.
    /// </summary>
    /// <remarks>
    ///     The file keeps at most <paramref name="maxLines"/> lines and erases the oldest <paramref name="linesToErase"/> when
    ///     it grows past them. Opening the same file again does nothing. The default file name swaps any character a file
    ///     name can't have, like a colon, for <c>_</c>.
    /// </remarks>
    /// <param name="path">The path of the file relative to the script or <see langword="null"/> for the game name with <c>.log</c>.</param>
    /// <param name="logLevel">The lowest level of a line in the file or <see langword="null"/> for the <c>logLevel</c> option.</param>
    /// <param name="maxLines">The number of lines the file can have before the oldest lines get erased.</param>
    /// <param name="linesToErase">The number of lines to erase when the file grows past <paramref name="maxLines"/>.</param>
    /// <returns>
    ///     The plugin.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet, <see cref="Shutdown"/> already ran, the file is outside of the folder of
    ///     the script, the level or the counts are invalid or the file doesn't open.
    /// </exception>
    public PluginBase LogToFile(string? path = null, string? logLevel = null, int maxLines = 4096, int linesToErase = 512)
    {
        ThrowIfNotReady();

        var level = ParseLogLevel(logLevel).Unwrap();
        _log!.AddFile(path, level, maxLines, linesToErase).Unwrap();

        return this;
    }

    /// <summary>
    ///     Watches a text file that the game appends lines to, like its log.
    /// </summary>
    /// <remarks>
    ///     The watcher is a LiveSplit <c>MemoryWatcher</c> whose <c>Current</c> is the last whole line. <see cref="Update"/> updates
    ///     it. The same file returns the same watcher. The watcher keeps its place in the file when the game process changes.
    /// </remarks>
    /// <param name="path">The path of the file, relative to the folder of the script.</param>
    /// <returns>
    ///     The watcher.
    /// </returns>
    /// <exception cref="ArgumentException">
    ///     <paramref name="path"/> isn't a valid path.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="path"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet or <see cref="Shutdown"/> already ran.
    /// </exception>
    /// <exception cref="NotSupportedException">
    ///     <paramref name="path"/> has a colon that isn't part of a drive.
    /// </exception>
    public FileWatcher WatchFile(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        ThrowIfNotReady();

        string fullPath = Path.GetFullPath(Path.Combine(ScriptFolder, path));
        if (_fileWatchers.Find(watcher => string.Equals(watcher.Path, fullPath, StringComparison.OrdinalIgnoreCase)) is { } found)
        {
            return found;
        }

        FileWatcher fileWatcher = new(fullPath, _ticks);
        _fileWatchers.Add(fileWatcher);

        _log!.Write(LogLevel.Debug, "watching file: " + fullPath);
        if (!File.Exists(fullPath))
        {
            _log.Write(LogLevel.Warning, "file missing: " + fullPath);
        }

        return fileWatcher;
    }

    /// <summary>
    ///     Updates every watcher of <see cref="Watchers"/> and every file watcher. Call it as the 1st line of <c>update {}</c>.
    /// </summary>
    /// <remarks>
    ///     The watchers update in 1 round on 1 tick, so chains that share the start of their path read it once. A watcher of the
    ///     round ignores the next update outside the round, like <c>UpdateAll(game)</c> of a list of the script after it.
    ///     The plugin watchers log why a read failed once per reason, like <c>watcher hp: reason</c>. They log <c>watcher hp: ok</c>
    ///     when the watcher reads again. A watcher that throws doesn't stop the other watchers. The call throws the 1st exception
    ///     again once every watcher updated.
    ///     Also writes a <see langword="null"/> <see cref="Game"/> to LiveSplit and connects to a game process that changed.
    ///     Without a game it only updates the file watchers.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet or <see cref="Shutdown"/> already ran.
    /// </exception>
    public void Update()
    {
        ThrowIfNotReady();

        // Skip the null when LiveSplit already moved on to another process, like after exit {} of a launcher.
        if (_clearedGame is not null && ReferenceEquals(_scriptHost.Game, _clearedGame))
        {
            _scriptHost.Game = null;
        }

        _clearedGame = null;

        Sync();

        _ticks.BeginRound();
        try
        {
            try
            {
                if (_process is { } game)
                {
                    _watchers!.UpdateAll(game);
                }
            }
            finally
            {
                foreach (var fileWatcher in _fileWatchers)
                {
                    _ = fileWatcher.Update(_process);
                }
            }
        }
        finally
        {
            _ticks.EndRound();
        }
    }

    /// <summary>
    ///     Ends the setup of the watchers that <c>init {}</c> registered. Call it as the last line of <c>init {}</c>.
    /// </summary>
    /// <remarks>
    ///     Only checks the state of the plugin, because the watchers of this library don't need a setup step.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet or <see cref="Shutdown"/> already ran.
    /// </exception>
    public void Load()
    {
        ThrowIfNotReady();
    }

    /// <summary>
    ///     Closes the memory of the game process and removes every watcher. Call it in <c>exit {}</c>.
    /// </summary>
    /// <remarks>
    ///     The plugin does the same when the game process changes, so a script without this call recovers on the next tick.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet.
    /// </exception>
    public void Exit()
    {
        ThrowIfNotInitialized();

        Detach();
    }

    /// <summary>
    ///     Closes the memory of the game process and the log files and removes every watcher for good. Call it in
    ///     <c>shutdown {}</c>.
    /// </summary>
    /// <remarks>
    ///     Every later call that reads the game throws.
    /// </remarks>
    public void Shutdown()
    {
        _formatter?.Uninstall();
        _formatter = null;

        Detach();
        _log?.Dispose();
        _shutDown = true;
    }

    /// <summary>
    ///     Connects to the game process of the script and opens its memory once per process.
    /// </summary>
    /// <returns>
    ///     The memory of the game process or a failure when LiveSplit isn't connected to a game or the process doesn't open.
    ///     A new process returns a new memory.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet or <see cref="Shutdown"/> already ran.
    /// </exception>
    internal Result<PluginMemory> Connect()
    {
        ThrowIfNotReady();
        Sync();

        if (_memory is not null)
        {
            return _memory;
        }

        return _openError ?? GameError.NotConnected();
    }

    /// <summary>
    ///     Renders the JSON schema of the options file of the plugin, with the options of every part.
    /// </summary>
    /// <remarks>
    ///     A test of a plugin compares it with the schema file in its repo.
    /// </remarks>
    /// <returns>
    ///     The schema, indented, with LF line endings.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     A part writes a schema key with another value than the 1st part.
    /// </exception>
    protected internal string RenderOptionsSchema()
    {
        return _parts.RenderSchema();
    }

    /// <summary>
    ///     Writes a value as 1 line at a level under <c>asl-help</c>, like a warning of an engine plugin.
    /// </summary>
    /// <param name="level">The level of the line.</param>
    /// <param name="value">The value, formatted with the invariant culture. <see langword="null"/> writes an empty line.</param>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet.
    /// </exception>
    protected void Log(LogLevel level, object? value)
    {
        ThrowIfNotInitialized();

        _log!.Write(level, value);
    }

    /// <summary>
    ///     Adds the options of a part of the plugin, like the options of an engine. Call it in the constructor.
    /// </summary>
    /// <remarks>
    ///     The options file and the options object of a script set the root keys of every part in 1 flat object. A root key
    ///     of <typeparamref name="TOptions"/> that is a key of another part makes <see cref="Initialize()"/> and
    ///     <see cref="RenderOptionsSchema"/> throw an <see cref="InvalidOperationException"/>.
    /// </remarks>
    /// <typeparam name="TOptions">The options type.</typeparam>
    /// <returns>
    ///     The part, whose value <see cref="Initialize()"/> sets.
    /// </returns>
    protected OptionsPart<TOptions> AddOptions<TOptions>()
        where TOptions : class, new()
    {
        OptionsPart<TOptions> part = new();
        _parts.Add(part);

        return part;
    }

    // Read every option before the 1st change to the script, so a failure leaves the plugin uninitialized.
    private PluginBase Initialize(Func<Result> read)
    {
        string action = _scriptHost.CurrentAction;
        if (action != "startup")
        {
            throw new InvalidOperationException(SR.FormatInitializeOutsideStartup(action));
        }

        if (_initialized)
        {
            throw new InvalidOperationException(SR.InitializeTwice);
        }

        string scriptPath = _scriptHost.ScriptPath;
        _scriptFolder = Path.GetDirectoryName(scriptPath)!;
        read().Unwrap();

        var options = _options.Value;
        GameVersions versions = new(options.Versions);
        string gameName = options.GameName ?? Path.GetFileNameWithoutExtension(scriptPath);
        PluginLog log = new(gameName, options.LogLevel ?? LogLevel.Information, _scriptFolder, _scriptHost);

        // Close the opened files on every failure, also when LiveSplit throws.
        try
        {
            foreach (var file in options.LogFiles)
            {
                log.AddFile(file.Path, file.LogLevel, file.MaxLines, file.LinesToErase).Unwrap();
            }

            _settings.Add(options.Settings).Unwrap();

            var vars = _scriptHost.Vars;
            vars["Log"] = new Action<object?>(Log);
            vars["LogFormat"] = new LogFormatWriter(LogFormat);
        }
        catch
        {
            log.Dispose();
            throw;
        }

        _alerts = new(_scriptHost, log);
        _log = log;
        _versions = versions;
        _watchers = new(_ticks, log);
        _initialized = true;

        _formatter = new(_scriptHost, log);
        _formatter.Install();

        return this;
    }

    // Read the level of LogToFile here, because the options bind the level of a log file as a LogLevel already.
    private static Result<LogLevel?> ParseLogLevel(string? text)
    {
        if (text is null)
        {
            return Result.Ok<LogLevel?>(null);
        }

        if (!Choice.TryParse(text, out LogLevel level))
        {
            return LogFileError.InvalidLevel(text, string.Join(", ", Choice.GetNames<LogLevel>()));
        }

        return level;
    }

    // Compare by reference, because LiveSplit creates a new Process object for each process it connects to.
    private void Sync()
    {
        var game = ScriptGame();
        if (ReferenceEquals(game, _process))
        {
            return;
        }

        Detach();
        _process = game;

        if (game is null)
        {
            return;
        }

        // Keep the error until the process changes, so each use repeats why the plugin can't read the game.
        if (RemoteProcessMemory.Open(game, _log!.PluginLogger).TryUnwrap(out var remote, out var error))
        {
            _memory = new(remote);
        }
        else
        {
            _openError = GameError.NotOpened(error);
        }
    }

    // Compare by reference, because a null Game only clears the process it was set over.
    private Process? ScriptGame()
    {
        var game = _scriptHost.Game;

        return ReferenceEquals(game, _clearedGame) ? null : game;
    }

    private void Detach()
    {
        _memory?.Close();
        _memory = null;
        _openError = null;
        _process = null;
        _versions?.Reset();
        _watchers?.Clear();
    }

    private void ThrowIfNotInitialized()
    {
        if (!_initialized)
        {
            throw new InvalidOperationException(SR.NotInitialized);
        }
    }

    private void ThrowIfNotReady()
    {
        ThrowIfNotInitialized();

        if (_shutDown)
        {
            throw new InvalidOperationException(SR.ShutDown);
        }
    }
}
