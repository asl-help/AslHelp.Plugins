using AslHelp.Memory;
using AslHelp.Plugins.Errors;
using System;
using System.IO;
using System.Security.Cryptography;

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
        Base = (IntPtr)module.Range.Start;
        Name = module.Name;
        Path = module.Path;
        Size = (int)module.Range.Size;
        Module = module;
    }

    /// <summary>
    ///     Gets the address the module starts at.
    /// </summary>
    public IntPtr Base { get; }

    /// <summary>
    ///     Gets the file name of the module, like <c>game.exe</c>.
    /// </summary>
    public string Name { get; }

    /// <summary>
    ///     Gets the full path of the module file or <see langword="null"/> when Windows didn't return it.
    /// </summary>
    public string? Path { get; }

    /// <summary>
    ///     Gets the size of the module in memory, like <c>ModuleMemorySize</c> in LiveSplit.
    /// </summary>
    public int Size { get; }

    /// <summary>
    ///     Gets the SHA-256 of the module file as 64 lowercase hex digits or a failure when the path isn't known or the file
    ///     doesn't read.
    /// </summary>
    /// <remarks>
    ///     Keeps a hash once it worked and reads the file again after a failure.
    /// </remarks>
    internal Result<string> FileHash => field is { IsOk: true, Value: not null } ? field : field = ReadFileHash();

    /// <summary>
    ///     Gets the module that the memory lists, which an engine attaches to.
    /// </summary>
    internal MemoryModule Module { get; }

    /// <summary>
    ///     Gets the address range of the module in memory.
    /// </summary>
    internal MemoryRange Range => Module.Range;

    // Hash the file with SHA-256, because the hash option of a version takes that hash.
    private Result<string> ReadFileHash()
    {
        if (Path is null)
        {
            return ModuleFileError.PathUnknown(Name);
        }

        try
        {
            // Let other handles write and delete the file, because a running game keeps its own files open.
            using FileStream stream = new(Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var sha256 = SHA256.Create();

            return Convert.ToHexStringLower(sha256.ComputeHash(stream));
        }
        // Catch ArgumentException and NotSupportedException too, because an empty or malformed path throws them.
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException or UnauthorizedAccessException)
        {
            return ModuleFileError.Unreadable(Path, ex.Message);
        }
    }
}
