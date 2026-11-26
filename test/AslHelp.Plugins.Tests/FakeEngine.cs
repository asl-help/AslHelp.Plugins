using AslHelp.Memory.Remote;
using System.Diagnostics;

namespace AslHelp.Plugins.Tests;

/// <summary>
///     Provides an engine that counts its attaches and returns a new surface per attach.
/// </summary>
internal sealed class FakeEngine : IEngine<object>
{
    /// <summary>
    ///     Gets the number of attaches.
    /// </summary>
    public int Attaches { get; private set; }

    /// <summary>
    ///     Gets or sets the error the next attach fails with or <see langword="null"/> for an attach that works.
    /// </summary>
    public ResultError? Error { get; set; }

    /// <summary>
    ///     Gets the game of the last attach.
    /// </summary>
    public Process? Game { get; private set; }

    /// <summary>
    ///     Gets the memory of the last attach.
    /// </summary>
    public RemoteProcessMemory? Memory { get; private set; }

    /// <inheritdoc/>
    public Result<object> Attach(Process game, RemoteProcessMemory memory)
    {
        Attaches++;
        Game = game;
        Memory = memory;

        if (Error is { } error)
        {
            Error = null;
            return error;
        }

        return new object();
    }
}
