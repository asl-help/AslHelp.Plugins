using AslHelp.Memory;
using AslHelp.Memory.Remote;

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
    ///     <see cref="AttachedEngine{TSurface}"/> calls it again 64 uses after a failure, so a game that doesn't fit doesn't get
    ///     its executable scanned on every <c>init {}</c>. Return an <see cref="Errors.AttachNotReadyError"/> to have it called
    ///     again on the next use, like for a game that's still starting.
    /// </remarks>
    /// <param name="memory">The open memory of the game process, which stays open until the process changes.</param>
    /// <param name="mainModule">The executable of the game process.</param>
    /// <returns>
    ///     The surface or a failure when the game doesn't contain the engine.
    /// </returns>
    Result<TSurface> Attach(RemoteProcessMemory memory, MemoryModule mainModule);
}
