namespace AslHelp.Plugins.Errors;

/// <summary>
///     Represents a game version that the plugin can't detect.
/// </summary>
internal abstract record VersionError : ResultError
{
    /// <summary>
    ///     Creates the error for a module file that can't be opened or read.
    /// </summary>
    /// <param name="path">The full path of the file.</param>
    /// <param name="reason">The message of the failed read.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static VersionError FileNotRead(string path, string reason)
    {
        return new FileNotReadError(path, reason);
    }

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
    ///     Creates the error for a module whose file path Windows didn't return.
    /// </summary>
    /// <param name="moduleName">The name of the module.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static VersionError ModulePathUnknown(string moduleName)
    {
        return new ModulePathUnknownError(moduleName);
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

file sealed record FileNotReadError(
    string Path,
    string Reason) : VersionError
{
    public override string Message => SR.FormatVersionFileNotRead(Path, Reason);
}

file sealed record HashInvalidError(
    string Name,
    string Hash) : VersionError
{
    public override string Message => SR.FormatVersionHashInvalid(Name, Hash);
}

file sealed record ModulePathUnknownError(
    string ModuleName) : VersionError
{
    public override string Message => SR.FormatVersionModulePathUnknown(ModuleName);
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
