namespace AslHelp.Plugins.Errors;

/// <summary>
///     Represents options that the plugin can't read.
/// </summary>
internal abstract record OptionsError : ResultError
{
    /// <summary>
    ///     Creates the error for an options file that doesn't exist.
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static OptionsError FileNotFound(string path)
    {
        return new FileNotFoundError(path);
    }

    /// <summary>
    ///     Creates the error for an options file that doesn't read or an options object that doesn't serialize.
    /// </summary>
    /// <param name="source">Where the options came from, like the path of the file.</param>
    /// <param name="reason">The message of the failed read.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static OptionsError Invalid(string source, string reason)
    {
        return new InvalidError(source, reason);
    }

    /// <summary>
    ///     Creates the error for a value passed as the options object that can't have options, like a delegate.
    /// </summary>
    /// <param name="typeName">The name of the type of the value.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static OptionsError NotOptions(string typeName)
    {
        return new NotOptionsError(typeName);
    }
}

file sealed record FileNotFoundError(
    string Path) : OptionsError
{
    public override string Message => SR.FormatOptionsFileNotFound(Path);
}

file sealed record InvalidError(
    string Source,
    string Reason) : OptionsError
{
    public override string Message => SR.FormatOptionsInvalid(Source, Reason);
}

file sealed record NotOptionsError(
    string TypeName) : OptionsError
{
    public override string Message => SR.FormatOptionsNotOptions(TypeName);
}
