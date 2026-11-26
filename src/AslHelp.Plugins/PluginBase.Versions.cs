using System;

namespace AslHelp.Plugins;

public abstract partial class PluginBase
{
    /// <summary>
    ///     Gets the name of the 1st version of the <c>versions</c> option that matches the game process.
    /// </summary>
    /// <remarks>
    ///     A version matches when its hash and its memory size match its module, the main module by default. A version whose
    ///     module isn't loaded doesn't match. Logs the result once per game process. When nothing matches, the log also gets
    ///     the hash and the memory size of the main module to copy into the option.
    /// </remarks>
    /// <value>
    ///     The name or an empty string when nothing matches, like the default <c>version</c> of LiveSplit.
    /// </value>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet, <see cref="Shutdown"/> already ran, LiveSplit isn't connected to a game,
    ///     the <c>versions</c> option is empty or a module file can't be read.
    /// </exception>
    public string Version
    {
        get
        {
            var memory = Memory;

            return Unwrap(_versions!.Detect(memory, _log!));
        }
    }

    /// <summary>
    ///     Gets the SHA256 hash of the file of a module of the game process.
    /// </summary>
    /// <param name="module">The file name of the module like <c>game.dll</c> or <see langword="null"/> for the main module.</param>
    /// <returns>
    ///     The hash as 64 lowercase hex digits.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet, <see cref="Shutdown"/> already ran, LiveSplit isn't connected to a game,
    ///     the module isn't loaded or its file can't be read.
    /// </exception>
    public string GetHash(string? module = null)
    {
        var memory = Memory;

        return Unwrap((module is null ? memory.MainModule : memory.GetModule(module)).Module.GetFileHash());
    }

    /// <summary>
    ///     Gets the size of a module of the game process in memory, like <c>ModuleMemorySize</c> in LiveSplit.
    /// </summary>
    /// <param name="module">The file name of the module like <c>game.dll</c> or <see langword="null"/> for the main module.</param>
    /// <returns>
    ///     The size in bytes.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet, <see cref="Shutdown"/> already ran, LiveSplit isn't connected to a game
    ///     or the module isn't loaded.
    /// </exception>
    public int GetMemorySize(string? module = null)
    {
        var memory = Memory;

        return (module is null ? memory.MainModule : memory.GetModule(module)).Size;
    }
}
