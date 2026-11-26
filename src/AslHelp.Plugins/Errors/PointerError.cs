namespace AslHelp.Plugins.Errors;

/// <summary>
///     Represents a LiveSplit <c>DeepPointer</c> that doesn't lead to an address.
/// </summary>
internal abstract record PointerError : ResultError
{
    /// <summary>
    ///     Creates the error for a pointer path that doesn't resolve, like on a null pointer or a module that isn't loaded.
    /// </summary>
    /// <returns>
    ///     The error.
    /// </returns>
    public static PointerError Unresolved()
    {
        return new UnresolvedError();
    }
}

file sealed record UnresolvedError : PointerError
{
    public override string Message => SR.PointerUnresolved;
}
