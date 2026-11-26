using AslHelp.Logging;
using AslHelp.Plugins.Errors;
using AslHelp.Plugins.Logging;
using AslHelp.Plugins.Options;
using System;
using System.Collections.Generic;
using System.Globalization;

namespace AslHelp.Plugins.Versions;

/// <summary>
///     Detects the game version from the <c>versions</c> option, once per game process.
/// </summary>
internal sealed class GameVersions
{
    private const int Sha256HexDigits = 64;

    private readonly List<VersionOptions> _versions;

    private string? _detected;
    private bool _loggedNone;

    private GameVersions(List<VersionOptions> versions)
    {
        _versions = versions;
    }

    /// <summary>
    ///     Creates the versions of the <c>versions</c> option.
    /// </summary>
    /// <remarks>
    ///     Checks the entries here, because the options check of Shared doesn't check the rules of an entry in a list.
    /// </remarks>
    /// <param name="versions">The versions in the order of the option.</param>
    /// <returns>
    ///     The versions or a failure when a version doesn't have a name, doesn't set a hash or a memory size or its hash
    ///     isn't 64 hex digits.
    /// </returns>
    public static Result<GameVersions> Create(List<VersionOptions> versions)
    {
        for (int i = 0; i < versions.Count; i++)
        {
            // Read a JSON null as an empty version, like an empty object.
            if (versions[i] is not { Version: { Length: > 0 } name } version)
            {
                return VersionError.NoName(i + 1);
            }

            if (version is { Hash: null, MemorySize: null })
            {
                return VersionError.NoHashOrMemorySize(name);
            }

            if (version.Hash is { } hash && !IsSha256(hash))
            {
                return VersionError.HashInvalid(name, hash);
            }
        }

        return new GameVersions(versions);
    }

    /// <summary>
    ///     Detects the version of the game process.
    /// </summary>
    /// <remarks>
    ///     The 1st version whose checks all match wins. A version whose module isn't loaded doesn't match. Logs the result
    ///     once per process and logs the hash and the memory size of the main module when nothing matches.
    /// </remarks>
    /// <param name="memory">The memory of the game process.</param>
    /// <param name="log">The log of the plugin.</param>
    /// <returns>
    ///     The name of the version, an empty string when nothing matches or a failure when the option is empty or a module
    ///     file can't be hashed.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     Windows didn't list the modules of the game process.
    /// </exception>
    public Result<string> Detect(PluginMemory memory, PluginLog log)
    {
        if (_versions.Count == 0)
        {
            return VersionError.NoEntries();
        }

        if (_detected is not null)
        {
            return _detected;
        }

        foreach (var version in _versions)
        {
            if (!Matches(version, memory).TryUnwrap(out bool matches, out var error))
            {
                return error;
            }

            if (matches)
            {
                _detected = version.Version;
                log.Write(LogLevel.Information, "version: " + _detected);

                return _detected;
            }
        }

        // Log a miss once but don't keep it, because the game can load the module of a version later.
        if (!_loggedNone)
        {
            var main = memory.MainModule;
            if (!main.Module.GetFileHash().TryUnwrap(out string? hash, out var error))
            {
                return error;
            }

            log.Write(LogLevel.Information, "version: none");
            log.Write(LogLevel.Information, "hash: " + hash);
            log.Write(LogLevel.Information, "memory size: " + main.Size.ToString(CultureInfo.InvariantCulture));
            _loggedNone = true;
        }

        return "";
    }

    /// <summary>
    ///     Clears the detected version when the game process changes.
    /// </summary>
    public void Reset()
    {
        _detected = null;
        _loggedNone = false;
    }

    private static bool IsSha256(string hash)
    {
        if (hash.Length != Sha256HexDigits)
        {
            return false;
        }

        foreach (char c in hash)
        {
            if (!Uri.IsHexDigit(c))
            {
                return false;
            }
        }

        return true;
    }

    private static Result<bool> Matches(VersionOptions version, PluginMemory memory)
    {
        var module = version.Module is null ? memory.MainModule : memory.FindModule(version.Module);
        if (module is null)
        {
            return false;
        }

        if (version.MemorySize is { } size && module.Size != size)
        {
            return false;
        }

        if (version.Hash is null)
        {
            return true;
        }

        if (!module.Module.GetFileHash().TryUnwrap(out string? hash, out var error))
        {
            return error;
        }

        return string.Equals(hash, version.Hash, StringComparison.OrdinalIgnoreCase);
    }
}
