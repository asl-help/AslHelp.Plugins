using AslHelp.Memory;
using System;

namespace AslHelp.Plugins;

/// <summary>
///     Represents a module of the game process, like its executable or a dll.
/// </summary>
public sealed class PluginModule
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="PluginModule"/> class.
    /// </summary>
    /// <param name="module">The module that the memory lists.</param>
    internal PluginModule(MemoryModule module)
    {
        Base = PluginMemory.ToIntPtr(module.Range.Start);
        Module = module;
        Name = module.Name;
        Path = module.Path;
        Size = (int)module.Range.Size;
    }

    /// <summary>
    ///     Gets the address the module starts at.
    /// </summary>
    public IntPtr Base { get; }

    /// <summary>
    ///     Gets the module that the memory lists, which an engine attaches to.
    /// </summary>
    internal MemoryModule Module { get; }

    /// <summary>
    ///     Gets the file name of the module, like <c>game.exe</c>.
    /// </summary>
    public string Name { get; }

    /// <summary>
    ///     Gets the full path of the module file or <see langword="null"/> when Windows didn't return it.
    /// </summary>
    public string? Path { get; }

    /// <summary>
    ///     Gets the address range of the module in memory.
    /// </summary>
    internal MemoryRange Range => Module.Range;

    /// <summary>
    ///     Gets the size of the module in memory, like <c>ModuleMemorySize</c> in LiveSplit.
    /// </summary>
    public int Size { get; }
}
