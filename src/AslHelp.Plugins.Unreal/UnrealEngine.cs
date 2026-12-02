using AslHelp.Engines.Profiles;
using AslHelp.Engines.Unreal;
using AslHelp.Engines.Unreal.Errors;
using AslHelp.Logging;
using AslHelp.Memory;
using AslHelp.Memory.Remote;
using AslHelp.Plugins.Errors;
using AslHelp.Plugins.Options;
using AslHelp.Plugins.Unreal.Errors;
using AslHelp.Plugins.Unreal.Options;
using System;
using System.IO;

namespace AslHelp.Plugins.Unreal;

/// <summary>
///     Attaches the Unreal engine library to the game process of the plugin with the profile document that fits the game.
/// </summary>
/// <param name="optionsPart">The options with the version, the configuration and the extra profile documents.</param>
/// <param name="scriptFolder">Gets the full path of the folder of the script, which a relative profile path starts in.</param>
/// <param name="logger">
///     Gets the logger of the plugin, which the attach lines and the globals and routes of the engine library go to.
/// </param>
internal sealed class UnrealEngine(
    OptionsPart<UnrealPluginOptions> optionsPart,
    Func<string> scriptFolder,
    Func<Logger> logger) : IEngine<UnrealSurface>
{
    private ProfileCatalog<UnrealProfile>? _catalog;
    private string? _loggedReason;
    private bool _loggedSelection;
    private RemoteProcessMemory? _memory;

    /// <inheritdoc/>
    /// <remarks>
    ///     Logs the detected version, the platform key and the picked document once per process, with the warning of the catalog when
    ///     it picked a document of a lower version. Logs <c>unreal attach: ok</c> or the reason of a failure, once per reason and process,
    ///     because LiveSplit runs <c>init {}</c> again until the attach works. A game whose name table isn't ready yet fails with an
    ///     <see cref="AttachNotReadyError"/>, so the plugin tries again on the next use.
    /// </remarks>
    public Result<UnrealSurface> Attach(RemoteProcessMemory memory, MemoryModule mainModule)
    {
        if (!ReferenceEquals(memory, _memory))
        {
            _memory = memory;
            _catalog = null;
            _loggedReason = null;
            _loggedSelection = false;
        }

        if (!AttachGame(memory, mainModule).TryUnwrap(out var surface, out var error))
        {
            if (error.Message != _loggedReason)
            {
                _loggedReason = error.Message;
                Log(LogLevel.Information, "unreal attach: " + error.Message);
            }

            return error;
        }

        Log(LogLevel.Information, "unreal attach: ok");

        return surface;
    }

    private Result<UnrealSurface> AttachGame(RemoteProcessMemory memory, MemoryModule mainModule)
    {
        if (!LoadCatalog().TryUnwrap(out var catalog, out var error))
        {
            return error;
        }

        var options = optionsPart.Value.Unreal;

        if (!UnrealTarget.Detect(memory, mainModule, options.Version, options.Configuration).TryUnwrap(out var target, out error)
            || !catalog.Select(target).TryUnwrap(out var selection, out error))
        {
            return error;
        }

        LogSelection(selection);

        if (!UnrealGame.Attach(memory, mainModule, selection.Profile, logger()).TryUnwrap(out var unrealGame, out error))
        {
            return error is AttachError { IsNotReady: true } ? new AttachNotReadyError(error) : error;
        }

        return new UnrealSurface(unrealGame, selection);
    }

    // Keep the catalog for the process once every document loaded. Build it again after a failed file and for a new process,
    // so a fixed or changed file works on the next init {}.
    private Result<ProfileCatalog<UnrealProfile>> LoadCatalog()
    {
        if (_catalog is not null)
        {
            return _catalog;
        }

        var catalog = UnrealProfile.CreateCatalog();

        foreach (string relativePath in optionsPart.Value.Unreal.Profiles)
        {
            string path;
            try
            {
                path = Path.GetFullPath(Path.Combine(scriptFolder(), relativePath));
            }
            catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
            {
                return ProfileError.PathInvalid(relativePath, ex.Message);
            }

            if (catalog.AddFile(path).TryUnwrapErr(out var error))
            {
                return error;
            }
        }

        _catalog = catalog;

        return catalog;
    }

    private void LogSelection(ProfileSelection<UnrealProfile> selection)
    {
        if (_loggedSelection)
        {
            return;
        }

        _loggedSelection = true;
        Log(LogLevel.Information, "unreal version: " + selection.Target.Version);
        Log(LogLevel.Information, "unreal platform: " + selection.Target.Key);
        Log(LogLevel.Information, "unreal profile: " + selection.Source);

        if (selection.Warning is { } warning)
        {
            Log(LogLevel.Warning, "unreal profile warning: " + warning);
        }
    }

    // Leave out the caller, so a sink at the trace level doesn't add a place in this file to a line of the plugin.
    private void Log(LogLevel level, string message)
    {
        logger().Log(new LogEvent(level, message, "", "", 0));
    }
}
