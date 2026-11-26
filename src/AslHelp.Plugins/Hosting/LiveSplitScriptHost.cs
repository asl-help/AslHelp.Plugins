using AslHelp.Plugins.Settings;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq.Expressions;
using System.Reflection;
using System.Windows.Forms;

namespace AslHelp.Plugins.Hosting;

/// <summary>
///     Provides the ASL script in the running LiveSplit that created the plugin.
/// </summary>
/// <remarks>
///     Reaches LiveSplit only through reflection, so the plugin doesn't need a compile reference to it.
///     Finds the script on the 1st use. That use has to be in a script action, because the search needs the compiled script
///     on the stack.
/// </remarks>
internal sealed class LiveSplitScriptHost : IScriptHost
{
    private const string CompiledScriptName = "CompiledScript";
    private const string ComponentTypeName = "LiveSplit.UI.Components.ASLComponent";
    private const BindingFlags PrivateField = BindingFlags.Instance | BindingFlags.NonPublic;
    private const BindingFlags PublicMember = BindingFlags.Instance | BindingFlags.Public;

    private Action<string, bool, string, string?>? _addSetting;
    private object? _component;
    private Func<object, Process?>? _getGame;
    private object? _script;
    private Action<object, Process?>? _setGame;
    private Action<string, string>? _setToolTip;
    private object? _settings;
    private object? _state;

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">
    ///     The 1st use isn't in a script action or LiveSplit doesn't have the members the plugin reads.
    /// </exception>
    public string CurrentAction
    {
        get
        {
            var module = CompiledScriptModule();
            Resolve(module);

            return module is not null && MethodOf(_script!, module) is { } method && ReadProperty(method, "Name") is string name
                ? name
                : "unknown";
        }
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">
    ///     The 1st use isn't in a script action or LiveSplit doesn't have the members the plugin reads.
    /// </exception>
    public Process? Game
    {
        get
        {
            Resolve();

            return _getGame!(_script!);
        }
        set
        {
            Resolve();

            _setGame!(_script!, value);
        }
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">
    ///     The 1st use isn't in a script action or LiveSplit doesn't have the members the plugin reads.
    /// </exception>
    public string ScriptPath
    {
        get
        {
            Resolve();

            // Read the public settings control, because ASLComponent keeps its settings in a private field.
            var getControl = FindMethod(_component!.GetType(), "GetSettingsControl");
            object layoutMode = Activator.CreateInstance(getControl.GetParameters()[0].ParameterType);
            object control = getControl.Invoke(_component, [layoutMode]);

            return (string)ReadProperty(control, "ScriptPath")!;
        }
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">
    ///     The 1st use isn't in a script action or LiveSplit doesn't have the members the plugin reads.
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
    ///     The 1st use isn't in a script action or LiveSplit doesn't have the members the plugin reads.
    /// </exception>
    public IDictionary<string, object?> Vars
    {
        get
        {
            Resolve();

            return field ??= (IDictionary<string, object?>)ReadProperty(_script!, "Vars")!;
        }
    }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">
    ///     LiveSplit already has a setting with the id or doesn't have the parent.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The 1st use isn't in a script action or LiveSplit doesn't have the members the plugin reads.
    /// </exception>
    public void AddSetting(Setting setting)
    {
        ResolveSettings();

        _addSetting!(setting.Id, setting.Enabled, setting.Label, setting.Parent);

        if (setting.ToolTip is not null)
        {
            _setToolTip!(setting.Id, setting.ToolTip);
        }
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">
    ///     The 1st use isn't in a script action or LiveSplit doesn't have the members the plugin reads.
    /// </exception>
    public bool Confirm(string text, string caption)
    {
        Resolve();

        var owner = ReadProperty(_state!, "Form") as IWin32Window;

        return MessageBox.Show(owner, text, caption, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidOperationException">
    ///     The 1st use isn't in a script action or LiveSplit doesn't have the members the plugin reads.
    /// </exception>
    public bool HasSetting(string id)
    {
        ResolveSettings();

        return ((IDictionary)ReadProperty(_settings!, "Settings")!).Contains(id);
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

        (_component, _state) = FindComponent(actionModule);
        _script = ReadProperty(_component, "Script")!;

        var scriptType = _script.GetType();
        var gameField = FindField(scriptType, "_game", PrivateField);

        var script = Expression.Parameter(typeof(object), "script");
        var game = Expression.Parameter(typeof(Process), "game");
        var field = Expression.Field(Expression.Convert(script, scriptType), gameField);

        _getGame = Expression.Lambda<Func<object, Process?>>(field, script).Compile();
        _setGame = Expression.Lambda<Action<object, Process?>>(Expression.Assign(field, game), script, game).Compile();
    }

    // Add through ASLSettings.AddSetting, because ASLSettingsBuilder.Add puts a top-level setting under the
    // CurrentDefaultParent of the script.
    private void ResolveSettings()
    {
        Resolve();

        if (_settings is not null)
        {
            return;
        }

        object settings = FindField(_script!.GetType(), "_settings", PrivateField).GetValue(_script);
        object builder = FindField(settings.GetType(), "Builder", PublicMember).GetValue(settings);

        _addSetting = (Action<string, bool, string, string?>)FindMethod(settings.GetType(), "AddSetting")
            .CreateDelegate(typeof(Action<string, bool, string, string?>), settings);
        _setToolTip = (Action<string, string>)FindMethod(builder.GetType(), "SetToolTip").CreateDelegate(typeof(Action<string, string>), builder);
        _settings = settings;
    }

    // Take the nearest compiled action, because an action can start the timer and run onStart {} inside it.
    private static Module? CompiledScriptModule()
    {
        foreach (var frame in new StackTrace().GetFrames())
        {
            if (frame.GetMethod() is { DeclaringType.Name: CompiledScriptName } method)
            {
                return method.Module;
            }
        }

        return null;
    }

    // Check the script of the splits first, then the scripts of the layout.
    private static (object Component, object State) FindComponent(Module actionModule)
    {
        if (Application.OpenForms["TimerForm"] is not { } timerForm || ReadProperty(timerForm, "CurrentState") is not { } state)
        {
            throw new InvalidOperationException(SR.HostLiveSplitNotFound);
        }

        var run = ReadProperty(state, "Run");
        var autoSplitter = run is null ? null : ReadProperty(run, "AutoSplitter");
        var splitsComponent = autoSplitter is null ? null : ReadProperty(autoSplitter, "Component");
        if (HasScript(splitsComponent, actionModule))
        {
            return (splitsComponent!, state);
        }

        var layout = ReadProperty(state, "Layout");
        if (layout is not null && ReadProperty(layout, "Components") is IEnumerable components)
        {
            foreach (object? component in components)
            {
                if (HasScript(component, actionModule))
                {
                    return (component!, state);
                }
            }
        }

        throw new InvalidOperationException(SR.HostScriptNotFound);
    }

    private static bool HasScript(object? component, Module actionModule)
    {
        return component?.GetType().FullName == ComponentTypeName
            && ReadProperty(component, "Script") is { } script
            && MethodOf(script, actionModule) is not null;
    }

    // Match the module, because LiveSplit compiles every action of a script into its own assembly.
    private static object? MethodOf(object script, Module actionModule)
    {
        if (FindField(script.GetType(), "_methods", PrivateField).GetValue(script) is not IEnumerable methods)
        {
            return null;
        }

        foreach (object? method in methods)
        {
            if (method is not null && ReadProperty(method, "Module") is Module module && module == actionModule)
            {
                return method;
            }
        }

        return null;
    }

    private static FieldInfo FindField(Type type, string name, BindingFlags flags)
    {
        return type.GetField(name, flags) ?? throw new InvalidOperationException(SR.FormatHostMemberNotFound(type.Name, name));
    }

    private static MethodInfo FindMethod(Type type, string name)
    {
        return type.GetMethod(name, PublicMember) ?? throw new InvalidOperationException(SR.FormatHostMemberNotFound(type.Name, name));
    }

    private static object? ReadProperty(object target, string name)
    {
        var type = target.GetType();
        var property = type.GetProperty(name, PublicMember)
            ?? throw new InvalidOperationException(SR.FormatHostMemberNotFound(type.Name, name));

        return property.GetValue(target);
    }
}
