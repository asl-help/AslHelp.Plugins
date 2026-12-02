namespace AslHelp.Plugins.Errors;

/// <summary>
///     Represents a game version that the plugin can't detect.
/// </summary>
internal abstract record VersionError : ResultError
{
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
}

file sealed record NoEntriesError : VersionError
{
    public override string Message => SR.VersionNoEntries;
}
