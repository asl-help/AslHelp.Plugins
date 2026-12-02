using AslHelp.Plugins.Hosting;
using AslHelp.Plugins.Settings;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;

namespace AslHelp.Plugins.Tests;

/// <summary>
///     Provides a script host that a test sets by hand.
/// </summary>
internal sealed class FakeScriptHost : IScriptHost
{
    /// <summary>
    ///     Gets the action the script is in and the line of <see cref="CurrentLine"/>.
    /// </summary>
    public ScriptCallSite CallSite
    {
        get
        {
            CallSiteReads++;

            return new(CurrentAction, CurrentLine);
        }
    }

    /// <summary>
    ///     Gets the number of reads of <see cref="CallSite"/>.
    /// </summary>
    public int CallSiteReads { get; private set; }

    /// <summary>
    ///     Gets or sets whether every question returns yes. The default is no.
    /// </summary>
    public bool ConfirmAnswer { get; set; }

    /// <summary>
    ///     Gets or sets the action the script is in. The default is <c>startup</c>.
    /// </summary>
    public string CurrentAction { get; set; } = "startup";

    /// <summary>
    ///     Gets or sets the line of the script that calls the plugin. The default is 0.
    /// </summary>
    public int CurrentLine { get; set; }

    /// <summary>
    ///     Gets or sets the game process of the script.
    /// </summary>
    public Process? Game { get; set; }

    /// <summary>
    ///     Gets the questions the plugin showed, in order.
    /// </summary>
    public List<(string Text, string Caption)> Prompts { get; } = [];

    /// <summary>
    ///     Gets or sets the exception that every module check throws, like LiveSplit without a field the host reads.
    /// </summary>
    public Exception? ScriptModuleError { get; set; }

    /// <summary>
    ///     Gets the modules that count as the actions of the script. The default is none.
    /// </summary>
    public HashSet<Module> ScriptModules { get; } = [];

    /// <summary>
    ///     Gets or sets the full path of the script file. The default is <c>Game.asl</c> in the temp folder.
    /// </summary>
    public string ScriptPath { get; set; } = Path.Combine(Path.GetTempPath(), "Game.asl");

    /// <summary>
    ///     Gets or sets the exception that every added setting throws, like LiveSplit without a member the plugin reads.
    /// </summary>
    public Exception? SettingError { get; set; }

    /// <summary>
    ///     Gets the settings of the script in the order of the adds. A test adds a setting of the script itself here.
    /// </summary>
    public List<Setting> Settings { get; } = [];

    /// <summary>
    ///     Gets the timer of the script.
    /// </summary>
    public FakeScriptTimer Timer { get; } = new();

    /// <summary>
    ///     Gets or sets the <c>vars</c> of the script. The default is an empty dictionary.
    /// </summary>
    public IDictionary<string, object?> Vars { get; set; } = new Dictionary<string, object?>();

    IScriptTimer IScriptHost.Timer => Timer;

    /// <inheritdoc/>
    public void AddSetting(Setting setting)
    {
        if (SettingError is not null)
        {
            throw SettingError;
        }

        Settings.Add(setting);
    }

    /// <inheritdoc/>
    public bool Confirm(string text, string caption)
    {
        Prompts.Add((text, caption));

        return ConfirmAnswer;
    }

    /// <inheritdoc/>
    public bool HasSetting(string id)
    {
        return Settings.Exists(setting => setting.Id == id);
    }

    /// <inheritdoc/>
    public bool IsScriptModule(Module module)
    {
        if (ScriptModuleError is not null)
        {
            throw ScriptModuleError;
        }

        return ScriptModules.Contains(module);
    }
}
