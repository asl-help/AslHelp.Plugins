using AslHelp.Plugins;
using AslHelp.Plugins.Hosting;
using AslHelp.Plugins.Unreal;
using AslHelp.Plugins.Unreal.Options;
using System;
using System.Diagnostics.CodeAnalysis;

/// <summary>
///     Provides the Unreal plugin of a LiveSplit script, which reads games of Unreal Engine 3, 4 and 5.
/// </summary>
/// <remarks>
///     A script creates it with <c>Assembly.Load(File.ReadAllBytes("Components/asl-help-unreal")).CreateInstance("Plugin")</c>.
/// </remarks>
[SuppressMessage("Design", "CA1050:Declare types in namespaces", Justification = "The load line creates the type Plugin of the global namespace.")]
public sealed class Plugin : PluginBase
{
    private readonly AttachedEngine<UnrealSurface> _unreal;

    /// <summary>
    ///     Initializes a new instance of the <see cref="Plugin"/> class for the LiveSplit script that creates it.
    /// </summary>
    public Plugin()
        : this(new LiveSplitScriptHost())
    {
    }

    /// <summary>
    ///     Initializes a new instance of the <see cref="Plugin"/> class.
    /// </summary>
    /// <param name="scriptHost">The script runtime the plugin runs in.</param>
    internal Plugin(IScriptHost scriptHost)
        : base(scriptHost)
    {
        var optionsPart = AddOptions<UnrealPluginOptions>();
        _unreal = new(this, new UnrealEngine(optionsPart, () => ScriptFolder, () => Logger));
    }

    /// <summary>
    ///     Gets the roots and the packages of the game, like <c>GWorld</c> and <c>GetPackage("/Script/Engine")</c>.
    /// </summary>
    /// <remarks>
    ///     Attaches on the 1st use per game process with the profile document that fits the engine version of the game.
    ///     A failed attach throws, so LiveSplit runs <c>init {}</c> again until the game is ready. The plugin tries again on the next use
    ///     while name 0 of the name table doesn't read yet and 64 uses later after any other failure.
    /// </remarks>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="PluginBase.Initialize()"/> didn't run yet, <see cref="PluginBase.Shutdown"/> already ran, LiveSplit isn't
    ///     connected to a game, the engine version doesn't read, a document of <c>unreal.profiles</c> doesn't load or the attach fails.
    /// </exception>
    public UnrealSurface Unreal => _unreal.Surface;
}
