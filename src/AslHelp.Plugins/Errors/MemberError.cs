namespace AslHelp.Plugins.Errors;

/// <summary>
///     Represents a member or an item that a script reads through <see langword="dynamic"/> and a value doesn't have.
/// </summary>
internal abstract record MemberError : ResultError
{
    /// <summary>
    ///     Creates the error for an index with more than 1 key, like <c>chain[1, 2]</c>.
    /// </summary>
    /// <param name="text">The text of the value, like the path of a chain.</param>
    /// <param name="count">The number of keys.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static MemberError IndexCount(string text, int count)
    {
        return new IndexCountError(text, count);
    }

    /// <summary>
    ///     Creates the error for a key that isn't an integer, a string or a bool, like <c>chain[1.5]</c>.
    /// </summary>
    /// <param name="text">The text of the value, like the path of a chain.</param>
    /// <param name="keyTypeName">The name of the type of the key.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static MemberError KeyInvalid(string text, string keyTypeName)
    {
        return new KeyInvalidError(text, keyTypeName);
    }

    /// <summary>
    ///     Creates the error for a member that a struct doesn't have.
    /// </summary>
    /// <param name="typeName">The name of the struct type.</param>
    /// <param name="name">The name of the member.</param>
    /// <param name="memberNames">The names of the members the struct has, comma-separated.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static MemberError NotFound(string typeName, string name, string memberNames)
    {
        return new NotFoundError(typeName, name, memberNames);
    }

    /// <summary>
    ///     Creates the error for an index on a value that doesn't have items.
    /// </summary>
    /// <param name="text">The text of the value.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static MemberError NotIndexable(string text)
    {
        return new NotIndexableError(text);
    }
}

file sealed record IndexCountError(
    string Text,
    int Count) : MemberError
{
    public override string Message => SR.FormatMemberIndexCount(Text, Count);
}

file sealed record KeyInvalidError(
    string Text,
    string KeyTypeName) : MemberError
{
    public override string Message => SR.FormatMemberKeyInvalid(Text, KeyTypeName);
}

file sealed record NotFoundError(
    string TypeName,
    string Name,
    string MemberNames) : MemberError
{
    public override string Message => SR.FormatMemberNotFound(TypeName, Name, MemberNames);
}

file sealed record NotIndexableError(
    string Text) : MemberError
{
    public override string Message => SR.FormatMemberNotIndexable(Text);
}
