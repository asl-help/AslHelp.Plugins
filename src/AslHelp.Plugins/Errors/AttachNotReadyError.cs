namespace AslHelp.Plugins.Errors;

/// <summary>
///     Represents an attach that failed because the game isn't ready yet, like a game that's still starting.
/// </summary>
/// <remarks>
///     An engine returns it from <see cref="IEngine{TSurface}.Attach"/>, so <see cref="AttachedEngine{TSurface}"/> tries again on the
///     next use instead of 64 uses later.
/// </remarks>
/// <param name="Cause">The error of the engine library.</param>
public sealed record AttachNotReadyError(
    ResultError Cause) : ResultError
{
    /// <inheritdoc/>
    public override string Message => Cause.Message;
}
