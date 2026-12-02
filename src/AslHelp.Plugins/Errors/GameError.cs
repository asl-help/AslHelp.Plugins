using System;
using System.ComponentModel;

namespace AslHelp.Plugins.Errors;

/// <summary>
///     Represents a game process that the plugin can't read.
/// </summary>
internal abstract record GameError : ResultError
{
    private const int AccessDenied = 5;

    // Compare with the message Windows formats for access denied, because the error of the memory only has that message and not the code.
    private static readonly string _accessDeniedReason = new Win32Exception(AccessDenied).Message;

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
    ///     Creates the error for a game process that the memory couldn't open.
    /// </summary>
    /// <param name="cause">The error of the memory, which ends with the system message of Windows.</param>
    /// <returns>
    ///     The error, with a hint to run LiveSplit as admin when Windows denied access.
    /// </returns>
    public static GameError NotOpened(ResultError cause)
    {
        return cause.Message.EndsWith(_accessDeniedReason, StringComparison.Ordinal) ? new AccessDeniedError(cause) : new NotOpenedError(cause);
    }
}

file sealed record AccessDeniedError(
    ResultError Cause) : GameError
{
    public override string Message => SR.FormatGameAccessDenied(Cause.Message.TrimEnd('.'));
}

file sealed record NotConnectedError : GameError
{
    public override string Message => SR.GameNotConnected;
}

file sealed record NotOpenedError(
    ResultError Cause) : GameError
{
    public override string Message => Cause.Message;
}
