using AslHelp.Plugins.Settings;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;

namespace AslHelp.Plugins.Hosting;

/// <summary>
///     Provides the parts of the script runtime that a plugin uses.
/// </summary>
internal interface IScriptHost
{
    /// <summary>
    ///     Gets the action and the line of the script that called the plugin.
    /// </summary>
    /// <remarks>
    ///     Reads the line numbers of every frame on the stack, so it costs much more than <see cref="CurrentAction"/>.
    /// </remarks>
    ScriptCallSite CallSite { get; }

    /// <summary>
    ///     Gets the action the script runs right now, like <c>startup</c> or <c>init</c>. Returns <c>unknown</c> outside of an action.
    /// </summary>
    string CurrentAction { get; }

    /// <summary>
    ///     Gets or sets the game process of the script.
    /// </summary>
    /// <remarks>
    ///     <see langword="null"/> makes the runtime look for the process again.
    /// </remarks>
    Process? Game { get; set; }

    /// <summary>
    ///     Gets the full path of the script file.
    /// </summary>
    string ScriptPath { get; }

    /// <summary>
    ///     Gets the timer the script runs in.
    /// </summary>
    IScriptTimer Timer { get; }

    /// <summary>
    ///     Gets the <c>vars</c> of the script by member name.
    /// </summary>
    IDictionary<string, object?> Vars { get; }

    /// <summary>
    ///     Adds a setting to the settings of the script.
    /// </summary>
    /// <param name="setting">The setting.</param>
    void AddSetting(Setting setting);

    /// <summary>
    ///     Shows a yes or no question to the user.
    /// </summary>
    /// <param name="text">The question.</param>
    /// <param name="caption">The title of the question window.</param>
    /// <returns>
    ///     <see langword="true"/> when the user picked yes.
    /// </returns>
    bool Confirm(string text, string caption);

    /// <summary>
    ///     Determines whether the settings of the script have a setting with an id, also a setting the script added itself.
    /// </summary>
    /// <param name="id">The id.</param>
    /// <returns>
    ///     <see langword="true"/> when the setting exists.
    /// </returns>
    bool HasSetting(string id);

    /// <summary>
    ///     Determines whether a module is the compiled code of an action of the script.
    /// </summary>
    /// <remarks>
    ///     Returns <see langword="false"/> before the 1st use in a script action, because the host only finds the script then.
    /// </remarks>
    /// <param name="module">The module.</param>
    /// <returns>
    ///     <see langword="true"/> when the module is an action of the script.
    /// </returns>
    bool IsScriptModule(Module module);
}
