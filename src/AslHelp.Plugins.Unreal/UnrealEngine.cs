using AslHelp.Engines.Profiles;
using AslHelp.Engines.Unreal;
using AslHelp.Logging;
using AslHelp.Memory;
using AslHelp.Memory.Remote;
using AslHelp.Options;
using AslHelp.Plugins.Options;
using AslHelp.Plugins.Unreal.Errors;
using AslHelp.Plugins.Unreal.Options;
using System;
using System.IO;

namespace AslHelp.Plugins.Unreal;

/// <summary>
///     Attaches the Unreal engine library to the game process of the plugin with the profile document that fits the game.
/// </summary>
/// <param name="optionsPart">The options with the version, the configuration, the guess handling and the extra profile documents.</param>
/// <param name="scriptFolder">Gets the full path of the folder of the script, which a relative profile path starts in.</param>
/// <param name="log">Writes a line at a level to the log of the plugin.</param>
internal sealed class UnrealEngine(
    OptionsPart<UnrealPluginOptions> optionsPart,
    Func<string> scriptFolder,
    Action<LogLevel, object?> log) : IEngine<UnrealSurface>
{
    private const string ConfigurationOption = "unreal.configuration";
    private const string GuessOption = "unreal.guess";

    private ProfileCatalog<UnrealProfile>? _catalog;
    private string? _loggedReason;
    private bool _loggedSelection;
    private RemoteProcessMemory? _memory;

    /// <inheritdoc/>
    /// <remarks>
    ///     Logs the detected version, the platform key and the picked document once per process, with the warning of the catalog when
    ///     it guessed. Logs <c>unreal attach: ok</c> or the reason of a failure, once per reason and process, because LiveSplit runs
    ///     <c>init {}</c> again until the attach works.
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
                log(LogLevel.Information, "unreal attach: " + error.Message);
            }

            return error;
        }

        log(LogLevel.Information, "unreal attach: ok");

        return surface;
    }

    private Result<UnrealSurface> AttachGame(RemoteProcessMemory memory, MemoryModule mainModule)
    {
        if (!LoadCatalog().TryUnwrap(out var catalog, out var error))
        {
            return error;
        }

        var options = optionsPart.Value.Unreal;

        // Parse the choices without a check, because Initialize already checked the values.
        UnrealConfiguration? configuration = options.Configuration is { } configurationName
            ? Choice.Parse<UnrealConfiguration>(configurationName, SR.OptionsOrigin, ConfigurationOption)
            : null;

        // Allow a guess by default, because a retail game on a patch that nobody measured usually fits the nearest document.
        var guessHandling = options.Guess is { } guessName
            ? Choice.Parse<ProfileGuessHandling>(guessName, SR.OptionsOrigin, GuessOption)
            : ProfileGuessHandling.Allow;

        if (!UnrealTarget.Detect(memory, mainModule, options.Version, configuration).TryUnwrap(out var target, out error)
            || !catalog.Select(target, guessHandling).TryUnwrap(out var selection, out error))
        {
            return error;
        }

        LogSelection(selection);

        if (!UnrealGame.Attach(memory, mainModule, selection).TryUnwrap(out var unrealGame, out error))
        {
            return error;
        }

        return new UnrealSurface(unrealGame);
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

        foreach (string? relativePath in optionsPart.Value.Unreal.Profiles)
        {
            // Check null here, because the options check of Shared doesn't check the items of a list.
            if (relativePath is null)
            {
                return ProfileError.PathNull();
            }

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
        log(LogLevel.Information, "unreal version: " + selection.Target.Version);
        log(LogLevel.Information, "unreal platform: " + selection.Target.Key);
        log(LogLevel.Information, "unreal profile: " + selection.Entry.Source);

        if (selection.Warning is { } warning)
        {
            log(LogLevel.Warning, "unreal profile warning: " + warning);
        }
    }
}
