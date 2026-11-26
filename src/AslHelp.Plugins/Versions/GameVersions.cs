using AslHelp.Logging;
using AslHelp.Plugins.Errors;
using AslHelp.Plugins.Logging;
using AslHelp.Plugins.Options;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;

namespace AslHelp.Plugins.Versions;

/// <summary>
///     Detects the game version from the <c>versions</c> option, once per game process.
/// </summary>
internal sealed class GameVersions
{
    private const int Sha256HexDigits = 64;

    private readonly Dictionary<string, string> _hashes = [with(StringComparer.OrdinalIgnoreCase)];
    private readonly Dictionary<string, VersionOptions> _versions;

    private string? _detected;
    private bool _loggedNone;

    private GameVersions(Dictionary<string, VersionOptions> versions)
    {
        _versions = versions;
    }

    /// <summary>
    ///     Creates the versions of the <c>versions</c> option.
    /// </summary>
    /// <remarks>
    ///     Checks the hashes here, because the options check of Shared doesn't check the values of a dictionary.
    /// </remarks>
    /// <param name="versions">The versions by name, in the order of the option.</param>
    /// <returns>
    ///     The versions or a failure when a version doesn't set a hash or a memory size or its hash isn't 64 hex digits.
    /// </returns>
    public static Result<GameVersions> Create(Dictionary<string, VersionOptions> versions)
    {
        foreach (var pair in versions)
        {
            // Read a JSON null as an empty version, like an empty object.
            if (pair.Value is null or { Hash: null, MemorySize: null })
            {
                return VersionError.NoHashOrMemorySize(pair.Key);
            }

            if (pair.Value.Hash is { } hash && !IsSha256(hash))
            {
                return VersionError.HashInvalid(pair.Key, hash);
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

        foreach (var pair in _versions)
        {
            if (!Matches(pair.Value, memory).TryUnwrap(out bool matches, out var error))
            {
                return error;
            }

            if (matches)
            {
                _detected = pair.Key;
                log.Write(LogLevel.Information, "version: " + pair.Key);

                return pair.Key;
            }
        }

        // Log a miss once but don't keep it, because the game can load the module of a version later.
        if (!_loggedNone)
        {
            var main = memory.MainModule;
            if (!Hash(main).TryUnwrap(out string? hash, out var error))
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
    ///     Gets the SHA256 hash of the file of a module, once per file.
    /// </summary>
    /// <param name="module">The module.</param>
    /// <returns>
    ///     The hash as 64 lowercase hex digits or a failure when the module doesn't have a path or its file can't be read.
    /// </returns>
    public Result<string> Hash(PluginModule module)
    {
        if (module.Path is not { } path)
        {
            return VersionError.ModulePathUnknown(module.Name);
        }

        if (_hashes.TryGetValue(path, out string? cached))
        {
            return cached;
        }

        try
        {
            // Share the write, because the game keeps its own files open.
            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sha256 = SHA256.Create();

            string hash = Convert.ToHexStringLower(sha256.ComputeHash(stream));
            _hashes[path] = hash;

            return hash;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return VersionError.FileNotRead(path, ex.Message);
        }
    }

    /// <summary>
    ///     Clears the hashes and the detected version when the game process changes.
    /// </summary>
    public void Reset()
    {
        _hashes.Clear();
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

    private Result<bool> Matches(VersionOptions version, PluginMemory memory)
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

        if (!Hash(module).TryUnwrap(out string? hash, out var error))
        {
            return error;
        }

        return string.Equals(hash, version.Hash, StringComparison.OrdinalIgnoreCase);
    }
}
