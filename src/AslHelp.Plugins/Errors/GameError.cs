using System.ComponentModel;

namespace AslHelp.Plugins.Errors;

/// <summary>
///     Represents a game process that the plugin can't read.
/// </summary>
internal abstract record GameError : ResultError
{
    private const int AccessDenied = 5;

    /// <summary>
    ///     Creates the error for a script that LiveSplit hasn't connected to a game.
    /// </summary>
    /// <returns>
    ///     The error.
    /// </returns>
    public static GameError NotConnected()
    {
        return new NotConnectedError();
    }

    /// <summary>
    ///     Creates the error for a game process that Windows refused to open.
    /// </summary>
    /// <param name="processId">The id of the process.</param>
    /// <param name="errorCode">The Win32 error code of the failed open.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static GameError NotOpened(int processId, int errorCode)
    {
        return errorCode == AccessDenied ? new AccessDeniedError(processId) : new NotOpenedError(processId, errorCode);
    }
}

file sealed record AccessDeniedError(
    int ProcessId) : GameError
{
    public override string Message => SR.FormatGameAccessDenied(ProcessId);
}

file sealed record NotConnectedError : GameError
{
    public override string Message => SR.GameNotConnected;
}

file sealed record NotOpenedError(
    int ProcessId,
    int ErrorCode) : GameError
{
    public override string Message => SR.FormatGameNotOpened(ProcessId, new Win32Exception(ErrorCode).Message);
}
