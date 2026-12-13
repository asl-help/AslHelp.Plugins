using AslHelp.Plugins.Settings;
using LiveSplit.ASL;
using LiveSplit.Model;
using LiveSplit.UI;
using LiveSplit.UI.Components;
using LiveSplit.View;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;

namespace AslHelp.Plugins.Hosting;

/// <summary>
///     Provides the ASL script in the running LiveSplit that created the plugin.
/// </summary>
/// <remarks>
///     Finds the script on the 1st use. That use has to be in a script action, because the search needs the compiled script
///     on the stack.
///     <see cref="ASLScript"/> keeps the game, the actions and the settings in private fields. The host creates the
///     <see cref="PrivateField"/> delegates for them on the 1st use, because creating the plugin must not load
///     LiveSplit.ScriptableAutoSplit.
/// </remarks>
internal sealed class LiveSplitScriptHost : IScriptHost
{
    private const string CompiledScriptName = "CompiledScript";

    private ASLComponent? _component;
    private ASLScript? _script;
    private LiveSplitState? _state;

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">
    ///     The 1st use isn't in a script action, the plugin doesn't run in LiveSplit or LiveSplit changed a private field the host
    ///     reads.
    /// </exception>
    public ScriptCallSite CallSite
    {
        get
        {
            // LiveSplit compiles an action with a #line directive and a PDB, so the frame has the line of the script file.
            var frame = CompiledScriptFrame(withLines: true);
            var module = frame?.GetMethod()?.Module;
            Resolve(module);

            return new(ActionOf(module), frame?.GetFileLineNumber() ?? 0);
        }
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">
    ///     The 1st use isn't in a script action, the plugin doesn't run in LiveSplit or LiveSplit changed a private field the host
    ///     reads.
    /// </exception>
    public string CurrentAction
    {
        get
        {
            var module = CompiledScriptModule();
            Resolve(module);

            return ActionOf(module);
        }
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">
    ///     The 1st use isn't in a script action, the plugin doesn't run in LiveSplit or LiveSplit changed a private field the host
    ///     reads.
    /// </exception>
    public Process? Game
    {
        get
        {
            Resolve();

            return ScriptFields.GetGame(_script!);
        }
        set
        {
            Resolve();

            ScriptFields.SetGame(_script!, value);
        }
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">
    ///     The 1st use isn't in a script action, the plugin doesn't run in LiveSplit or LiveSplit changed a private field the host
    ///     reads.
    /// </exception>
    public string ScriptPath
    {
        get
        {
            Resolve();

            // Read the public settings control, because ASLComponent keeps its settings in a private field.
            return ((ComponentSettings)_component!.GetSettingsControl(LayoutMode.Vertical)).ScriptPath;
        }
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">
    ///     The 1st use isn't in a script action, the plugin doesn't run in LiveSplit or LiveSplit changed a private field the host
    ///     reads.
    /// </exception>
    public IScriptTimer Timer
    {
        get
        {
            Resolve();

            return field ??= new LiveSplitTimer(_state!);
        }
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">
    ///     The 1st use isn't in a script action, the plugin doesn't run in LiveSplit or LiveSplit changed a private field the host
    ///     reads.
    /// </exception>
    public IDictionary<string, object?> Vars
    {
        get
        {
            Resolve();

            return _script!.Vars;
        }
    }

    private ASLSettings Settings
    {
        get
        {
            Resolve();

            return field ??= ScriptFields.GetSettings(_script!)!;
        }
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">
    ///     LiveSplit already has a setting with the id or doesn't have the parent.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The 1st use isn't in a script action, the plugin doesn't run in LiveSplit or LiveSplit changed a private field the host
    ///     reads.
    /// </exception>
    public void AddSetting(Setting setting)
    {
        var settings = Settings;

        // Add through ASLSettings.AddSetting, because ASLSettingsBuilder.Add puts a top-level setting under the
        // CurrentDefaultParent of the script.
        settings.AddSetting(setting.Id, setting.Enabled, setting.Label, setting.Parent);

        if (setting.ToolTip is not null)
        {
            settings.Builder.SetToolTip(setting.Id, setting.ToolTip);
        }
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">
    ///     The 1st use isn't in a script action, the plugin doesn't run in LiveSplit or LiveSplit changed a private field the host
    ///     reads.
    /// </exception>
    public bool Confirm(string text, string caption)
    {
        Resolve();

        return MessageBox.Show(_state!.Form, text, caption, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">
    ///     The 1st use isn't in a script action, the plugin doesn't run in LiveSplit or LiveSplit changed a private field the host
    ///     reads.
    /// </exception>
    public bool HasSetting(string id)
    {
        return Settings.Settings.ContainsKey(id);
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">
    ///     LiveSplit changed a private field the host reads.
    /// </exception>
    public bool IsScriptModule(Module module)
    {
        return _script is not null && MethodOf(_script, module) is not null;
    }

    private void Resolve()
    {
        Resolve(_script is null ? CompiledScriptModule() : null);
    }

    private void Resolve(Module? actionModule)
    {
        if (_script is not null)
        {
            return;
        }

        if (actionModule is null)
        {
            throw new InvalidOperationException(SR.HostNotInScript);
        }

        _state = Application.OpenForms.OfType<TimerForm>().FirstOrDefault()?.CurrentState
            ?? throw new InvalidOperationException(SR.HostLiveSplitNotFound);
        _component = FindComponent(_state, actionModule);
        _script = _component.Script;
    }

    private string ActionOf(Module? actionModule)
    {
        return actionModule is not null && MethodOf(_script!, actionModule) is { } method ? method.Name : "unknown";
    }

    private static Module? CompiledScriptModule()
    {
        return CompiledScriptFrame(withLines: false)?.GetMethod()?.Module;
    }

    // Take the nearest compiled action, because an action can start the timer and run onStart {} inside it.
    private static StackFrame? CompiledScriptFrame(bool withLines)
    {
        foreach (var frame in new StackTrace(withLines).GetFrames())
        {
            if (frame.GetMethod() is { DeclaringType.Name: CompiledScriptName })
            {
                return frame;
            }
        }

        return null;
    }

    // Check the script of the splits first, then the scripts of the layout.
    private static ASLComponent FindComponent(LiveSplitState state, Module actionModule)
    {
        foreach (var component in state.Layout.Components.Prepend(state.Run.AutoSplitter?.Component))
        {
            if (component is ASLComponent { Script: { } script } scriptComponent && MethodOf(script, actionModule) is not null)
            {
                return scriptComponent;
            }
        }

        throw new InvalidOperationException(SR.HostScriptNotFound);
    }

    // Match the module, because LiveSplit compiles every action of a script into its own assembly.
    private static ASLMethod? MethodOf(ASLScript script, Module actionModule)
    {
        if (ScriptFields.GetMethods(script) is not { } methods)
        {
            return null;
        }

        foreach (var method in methods)
        {
            if (method.Module == actionModule)
            {
                return method;
            }
        }

        return null;
    }
}

/// <summary>
///     Provides the private fields of <see cref="ASLScript"/> that the host reads and writes.
/// </summary>
/// <remarks>
///     Creates each delegate on its 1st use, so a field LiveSplit changed only breaks the members that use it.
/// </remarks>
file static class ScriptFields
{
    /// <summary>
    ///     Gets the getter of the game process of a script.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     LiveSplit changed the field.
    /// </exception>
    public static Func<ASLScript, Process?> GetGame => field ??= PrivateField.Getter<ASLScript, Process>("_game");

    /// <summary>
    ///     Gets the getter of the compiled actions of a script.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     LiveSplit changed the field.
    /// </exception>
    public static Func<ASLScript, ASLScript.Methods?> GetMethods => field ??= PrivateField.Getter<ASLScript, ASLScript.Methods>("_methods");

    /// <summary>
    ///     Gets the getter of the settings of a script.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     LiveSplit changed the field.
    /// </exception>
    public static Func<ASLScript, ASLSettings?> GetSettings => field ??= PrivateField.Getter<ASLScript, ASLSettings>("_settings");

    /// <summary>
    ///     Gets the setter of the game process of a script.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     LiveSplit changed the field.
    /// </exception>
    public static Action<ASLScript, Process?> SetGame => field ??= PrivateField.Setter<ASLScript, Process>("_game");
}
