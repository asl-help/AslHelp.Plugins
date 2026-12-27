using AslHelp.Memory;
using System;

namespace AslHelp.Plugins;

public abstract partial class PluginBase
{
    /// <summary>
    ///     Gets a function of the game by its offset in the main module.
    /// </summary>
    /// <remarks>
    ///     The call doesn't read or change the function. The 1st update of <see cref="PluginFunction.Calls"/> patches it.
    ///     A function belongs to 1 game process, so <c>init {}</c> gets it again for the next process.
    /// </remarks>
    /// <param name="baseOffset">The offset of the 1st instruction of the function from the base of the main module.</param>
    /// <returns>
    ///     The function.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet, <see cref="Shutdown"/> already ran or LiveSplit isn't connected to a game.
    /// </exception>
    public PluginFunction GetFunction(long baseOffset)
    {
        return GetFunction(Memory.MainModule, baseOffset);
    }

    /// <inheritdoc cref="GetFunction(long)"/>
    /// <summary>
    ///     Gets a function of the game by its offset in a module.
    /// </summary>
    /// <param name="module">The file name of the module, like <c>game.dll</c>, which matches ignoring case.</param>
    /// <param name="baseOffset">The offset of the 1st instruction of the function from the base of the module.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     <see cref="Initialize()"/> didn't run yet, <see cref="Shutdown"/> already ran, LiveSplit isn't connected to a game or the
    ///     module isn't loaded.
    /// </exception>
    public PluginFunction GetFunction(string module, long baseOffset)
    {
        return GetFunction(Memory.Modules[module], baseOffset);
    }

    /// <inheritdoc cref="GetFunction(long)"/>
    /// <summary>
    ///     Gets a function of the game by its offset in a module.
    /// </summary>
    /// <param name="module">The module, like <c>Memory.MainModule</c>.</param>
    /// <param name="baseOffset">The offset of the 1st instruction of the function from the base of the module.</param>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="module"/> is <see langword="null"/>.
    /// </exception>
    public PluginFunction GetFunction(PluginModule module, long baseOffset)
    {
        var address = PluginMemory.Start(module, baseOffset);

        // Format the offset as an Address, because it writes the same hex as an address in the log and takes long.MinValue too.
        string offset = baseOffset < 0 ? "-" + (default(Address) - baseOffset) : "+" + (default(Address) + baseOffset);

        return CreateFunction(address, module.Name + offset);
    }

    /// <inheritdoc cref="GetFunction(long)"/>
    /// <summary>
    ///     Gets a function of the game by its address, like the result of a scan.
    /// </summary>
    /// <param name="address">The address of the 1st instruction of the function.</param>
    public PluginFunction GetFunction(IntPtr address)
    {
        return CreateFunction(address);
    }

    private PluginFunction CreateFunction(IntPtr address, string? text = null)
    {
        // Connect first, because the call counters only exist for a connected game.
        var layout = Memory.Remote.Layout;
        var entry = (Address)address;

        return new(_ticks, _callCounters!, entry, text ?? layout.Truncate(entry).ToString(), _log!);
    }
}
