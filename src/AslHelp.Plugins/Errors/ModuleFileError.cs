namespace AslHelp.Plugins.Errors;

/// <summary>
///     Represents the file of a module that the plugin can't read.
/// </summary>
internal abstract record ModuleFileError : ResultError
{
    /// <summary>
    ///     Creates the error for a module whose path Windows didn't return.
    /// </summary>
    /// <param name="name">The file name of the module.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static ModuleFileError PathUnknown(string name)
    {
        return new PathUnknownError(name);
    }

    /// <summary>
    ///     Creates the error for a module file that doesn't open or read.
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    /// <param name="reason">The message of the failed read.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static ModuleFileError Unreadable(string path, string reason)
    {
        return new UnreadableError(path, reason);
    }
}

file sealed record PathUnknownError(
    string Name) : ModuleFileError
{
    public override string Message => SR.FormatModuleFilePathUnknown(Name);
}

file sealed record UnreadableError(
    string Path,
    string Reason) : ModuleFileError
{
    public override string Message => SR.FormatModuleFileUnreadable(Path, Reason);
}
