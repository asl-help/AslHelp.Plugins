namespace AslHelp.Plugins.Errors;

/// <summary>
///     Represents a game version that the plugin can't detect.
/// </summary>
internal abstract record VersionError : ResultError
{
    /// <summary>
    ///     Creates the error for a hash that isn't 64 hex digits.
    /// </summary>
    /// <param name="name">The name of the version.</param>
    /// <param name="hash">The hash of the version.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static VersionError HashInvalid(string name, string hash)
    {
        return new HashInvalidError(name, hash);
    }

    /// <summary>
    ///     Creates the error for a <c>versions</c> option without any entry.
    /// </summary>
    /// <returns>
    ///     The error.
    /// </returns>
    public static VersionError NoEntries()
    {
        return new NoEntriesError();
    }

    /// <summary>
    ///     Creates the error for a version without a hash and without a memory size.
    /// </summary>
    /// <param name="name">The name of the version.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static VersionError NoHashOrMemorySize(string name)
    {
        return new NoHashOrMemorySizeError(name);
    }
}

file sealed record HashInvalidError(
    string Name,
    string Hash) : VersionError
{
    public override string Message => SR.FormatVersionHashInvalid(Name, Hash);
}

file sealed record NoEntriesError : VersionError
{
    public override string Message => SR.VersionNoEntries;
}

file sealed record NoHashOrMemorySizeError(
    string Name) : VersionError
{
    public override string Message => SR.FormatVersionNoHashOrMemorySize(Name);
}
