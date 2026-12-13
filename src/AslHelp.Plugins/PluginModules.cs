using AslHelp.Memory;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace AslHelp.Plugins;

/// <summary>
///     Represents the loaded modules of the game process by file name, like <c>Modules["game.dll"]</c>.
/// </summary>
/// <remarks>
///     A <see langword="foreach"/> lists the modules again each time. A lookup by name lists them only when no module found
///     so far has the name, because a game can load a module after <c>init {}</c> started. A found module stays until a list
///     shows its name at another address, so its file is hashed once.
/// </remarks>
public sealed class PluginModules : IEnumerable<PluginModule>
{
    // The modules found so far by file name, ignoring case.
    private readonly Dictionary<string, PluginModule> _found = [with(StringComparer.OrdinalIgnoreCase)];
    private readonly PluginMemory _memory;

    /// <summary>
    ///     Initializes a new instance of the <see cref="PluginModules"/> class.
    /// </summary>
    /// <param name="memory">The memory of the game process, which lists the modules.</param>
    internal PluginModules(PluginMemory memory)
    {
        _memory = memory;
    }

    /// <summary>
    ///     Gets the file names of the modules found so far.
    /// </summary>
    public IEnumerable<string> Keys => [.. _found.Keys];

    /// <summary>
    ///     Gets the modules found so far.
    /// </summary>
    public IEnumerable<PluginModule> Values => [.. _found.Values];

    /// <summary>
    ///     Gets the loaded module with a file name, which matches ignoring case.
    /// </summary>
    /// <param name="name">The file name of the module, like <c>game.dll</c>.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="name"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The module isn't loaded, Windows didn't list the modules or the game process changed.
    /// </exception>
    public PluginModule this[string name]
    {
        get
        {
            ArgumentNullException.ThrowIfNull(name);

            return _memory.FindModule(name) ?? throw new InvalidOperationException(SR.FormatModuleNotFound(name));
        }
    }

    /// <summary>
    ///     Determines whether a module with a file name is loaded, without an exception when the modules don't list.
    /// </summary>
    /// <param name="name">The file name of the module, which matches ignoring case.</param>
    /// <returns>
    ///     <see langword="true"/> when the module is loaded.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="name"/> is <see langword="null"/>.
    /// </exception>
    public bool ContainsKey(string name)
    {
        return TryGetValue(name, out _);
    }

    /// <summary>
    ///     Lists the loaded modules of the game process.
    /// </summary>
    /// <returns>
    ///     The enumerator.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     Windows didn't list the modules or the game process changed.
    /// </exception>
    public IEnumerator<PluginModule> GetEnumerator()
    {
        return Keep(_memory.ListModules()).GetEnumerator();
    }

    /// <summary>
    ///     Gets the loaded module with a file name, without an exception when it isn't loaded or the modules don't list.
    /// </summary>
    /// <param name="name">The file name of the module, which matches ignoring case.</param>
    /// <param name="module">The module. <see langword="null"/> when it isn't loaded.</param>
    /// <returns>
    ///     <see langword="true"/> when the module is loaded.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="name"/> is <see langword="null"/>.
    /// </exception>
    public bool TryGetValue(string name, [NotNullWhen(true)] out PluginModule? module)
    {
        ArgumentNullException.ThrowIfNull(name);

        module = null;

        return !_memory.IsClosed && Find(name).TryUnwrap(out module, out _) && module is not null;
    }

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    /// <summary>
    ///     Finds a loaded module by file name without an exception for a module that isn't loaded.
    /// </summary>
    /// <param name="name">The file name of the module, which matches ignoring case.</param>
    /// <returns>
    ///     The module, <see langword="null"/> when it isn't loaded or a failure when Windows didn't list the modules.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     The game process changed.
    /// </exception>
    internal Result<PluginModule?> Find(string name)
    {
        // Skip the found modules once the game process changed, so the read of Remote throws for the old process.
        if (!_memory.IsClosed && _found.TryGetValue(name, out var found))
        {
            return found;
        }

        if (!_memory.Remote.GetModules().TryUnwrap(out var modules, out var error))
        {
            return error;
        }

        foreach (var module in Keep(modules))
        {
            if (string.Equals(module.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return module;
            }
        }

        return Result.Ok<PluginModule?>(null);
    }

    // Return the module found before for a name, so a module is the same object in a list and in a lookup and hashes its
    // file once. Keep a listed module that wasn't found before.
    private IEnumerable<PluginModule> Keep(IReadOnlyList<MemoryModule> modules)
    {
        HashSet<string> listed = [with(StringComparer.OrdinalIgnoreCase)];

        foreach (var module in modules)
        {
            // Compare only the 1st module of a name, because a lookup returns that one when 2 modules share a name.
            if (!listed.Add(module.Name))
            {
                yield return new(module);
                continue;
            }

            // Keep the module found before only while it stays at its address, because a game can load a module again elsewhere.
            if (_found.TryGetValue(module.Name, out var kept) && kept.Range == module.Range)
            {
                yield return kept;
                continue;
            }

            PluginModule fresh = new(module);
            _found[fresh.Name] = fresh;

            yield return fresh;
        }
    }
}
