namespace AslHelp.Plugins.Tests;

/// <summary>
///     Represents a failure with a message that a test picks.
/// </summary>
/// <param name="Text">The message.</param>
internal sealed record FakeError(string Text) : ResultError
{
    /// <inheritdoc/>
    public override string Message => Text;
}
