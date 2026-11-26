namespace AslHelp.Plugins.Unreal.Errors;

/// <summary>
///     Represents a profile document of the <c>unreal.profiles</c> option that the plugin can't load.
/// </summary>
internal abstract record ProfileError : ResultError
{
    /// <summary>
    ///     Creates the error for a path that doesn't resolve against the folder of the script, like a path with a <c>|</c>.
    /// </summary>
    /// <param name="path">The path as the option has it.</param>
    /// <param name="reason">The message of the path check.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static ProfileError PathInvalid(string path, string reason)
    {
        return new PathInvalidError(path, reason);
    }

    /// <summary>
    ///     Creates the error for a <see langword="null"/> entry of the option, like <c>"profiles": [null]</c>.
    /// </summary>
    /// <returns>
    ///     The error.
    /// </returns>
    public static ProfileError PathNull()
    {
        return new PathNullError();
    }
}

file sealed record PathInvalidError(
    string Path,
    string Reason) : ProfileError
{
    public override string Message => SR.FormatProfilePathInvalid(Path, Reason);
}

file sealed record PathNullError : ProfileError
{
    public override string Message => SR.ProfilePathNull;
}
