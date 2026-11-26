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
    ///     Creates the error for options that don't parse, don't bind or have a value that a check refuses.
    /// </summary>
    /// <param name="source">Where the options came from, like the path of the file.</param>
    /// <param name="reason">The message of the parser, the binder or the check.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static OptionsError Invalid(string source, string reason)
    {
        return new InvalidError(source, reason);
    }

    /// <summary>
    ///     Creates the error for options that aren't 1 JSON object.
    /// </summary>
    /// <param name="source">Where the options came from, like the path of the file.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static OptionsError NotAnObject(string source)
    {
        return new NotAnObjectError(source);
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

    /// <summary>
    ///     Creates the error for a root key that isn't an option of any part.
    /// </summary>
    /// <param name="source">Where the options came from, like the path of the file.</param>
    /// <param name="key">The unknown key.</param>
    /// <param name="knownKeys">The keys of every part, comma-separated.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static OptionsError UnknownKey(string source, string key, string knownKeys)
    {
        return new UnknownKeyError(source, key, knownKeys);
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

file sealed record NotAnObjectError(
    string Source) : OptionsError
{
    public override string Message => SR.FormatOptionsNotAnObject(Source);
}

file sealed record NotOptionsError(
    string TypeName) : OptionsError
{
    public override string Message => SR.FormatOptionsNotOptions(TypeName);
}

file sealed record UnknownKeyError(
    string Source,
    string Key,
    string KnownKeys) : OptionsError
{
    public override string Message => SR.FormatOptionsUnknownKey(Source, Key, KnownKeys);
}
