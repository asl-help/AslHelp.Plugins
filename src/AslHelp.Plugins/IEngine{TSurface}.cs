using AslHelp.Memory.Remote;
using System.Diagnostics;

namespace AslHelp.Plugins;

/// <summary>
///     Provides the surface of an engine for a script, like the classes and globals of the game.
/// </summary>
/// <typeparam name="TSurface">The type of the surface.</typeparam>
public interface IEngine<TSurface>
    where TSurface : class
{
    /// <summary>
    ///     Attaches to a game process.
    /// </summary>
    /// <remarks>
    ///     <see cref="AttachedEngine{TSurface}"/> calls it again after a failure, so a game that's still loading attaches on a
    ///     later try.
    /// </remarks>
    /// <param name="game">The game process.</param>
    /// <param name="memory">The open memory of <paramref name="game"/>, which stays open until the process changes.</param>
    /// <returns>
    ///     The surface or a failure when the game doesn't contain the engine.
    /// </returns>
    Result<TSurface> Attach(Process game, RemoteProcessMemory memory);
}
