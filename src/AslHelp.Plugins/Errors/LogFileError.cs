namespace AslHelp.Plugins.Errors;

/// <summary>
///     Represents a log file that the plugin can't open.
/// </summary>
internal abstract record LogFileError : ResultError
{
    /// <summary>
    ///     Creates the error for a log level that isn't a spelling of a level.
    /// </summary>
    /// <param name="level">The level the script passed.</param>
    /// <param name="levels">The spellings of every level, comma-separated.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static LogFileError InvalidLevel(string level, string levels)
    {
        return new InvalidLevelError(level, levels);
    }

    /// <summary>
    ///     Creates the error for line counts that don't fit together.
    /// </summary>
    /// <param name="maxLines">The number of lines the file can have.</param>
    /// <param name="linesToErase">The number of lines to erase when the file grows past <paramref name="maxLines"/>.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static LogFileError LineCounts(int maxLines, int linesToErase)
    {
        return new LineCountsError(maxLines, linesToErase);
    }

    /// <summary>
    ///     Creates the error for a log file that Windows refused to create.
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    /// <param name="reason">The message of the failed create.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static LogFileError NotOpened(string path, string reason)
    {
        return new NotOpenedError(path, reason);
    }

    /// <summary>
    ///     Creates the error for a log file outside of the folder of the script.
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    /// <param name="folder">The full path of the folder of the script.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static LogFileError OutsideScriptFolder(string path, string folder)
    {
        return new OutsideScriptFolderError(path, folder);
    }
}

file sealed record InvalidLevelError(
    string Level,
    string Levels) : LogFileError
{
    public override string Message => SR.FormatLogFileInvalidLevel(Level, Levels);
}

file sealed record LineCountsError(
    int MaxLines,
    int LinesToErase) : LogFileError
{
    public override string Message => SR.FormatLogFileLineCounts(MaxLines, LinesToErase);
}

file sealed record NotOpenedError(
    string Path,
    string Reason) : LogFileError
{
    public override string Message => SR.FormatLogFileNotOpened(Path, Reason);
}

file sealed record OutsideScriptFolderError(
    string Path,
    string Folder) : LogFileError
{
    public override string Message => SR.FormatLogFileOutsideScriptFolder(Path, Folder);
}
