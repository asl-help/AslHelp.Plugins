namespace AslHelp.Plugins.Errors;

/// <summary>
///     Represents a function of the game whose calls the plugin can't count.
/// </summary>
internal abstract record FunctionError : ResultError
{
    /// <summary>
    ///     Creates the error for a function whose 1st byte doesn't read.
    /// </summary>
    /// <param name="function">The text of the function.</param>
    /// <param name="reason">The message of the failed read.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static FunctionError EntryUnreadable(string function, string reason)
    {
        return new EntryUnreadableError(function, reason);
    }

    /// <summary>
    ///     Creates the error for a function whose patch failed.
    /// </summary>
    /// <param name="function">The text of the function.</param>
    /// <param name="reason">The message of the failed patch.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static FunctionError NotPatched(string function, string reason)
    {
        return new NotPatchedError(function, reason);
    }
}

file sealed record EntryUnreadableError(
    string Function,
    string Reason) : FunctionError
{
    public override string Message => SR.FormatFunctionEntryUnreadable(Function, Reason);
}

file sealed record NotPatchedError(
    string Function,
    string Reason) : FunctionError
{
    public override string Message => SR.FormatFunctionNotPatched(Function, Reason);
}
