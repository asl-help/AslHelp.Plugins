namespace AslHelp.Plugins.Errors;

/// <summary>
///     Represents settings that the plugin can't add.
/// </summary>
internal abstract record SettingError : ResultError
{
    /// <summary>
    ///     Creates the error for a table with fewer than 1 or more than 5 columns.
    /// </summary>
    /// <param name="columns">The number of columns of the table.</param>
    /// <param name="columnNames">The columns a table can have, comma-separated.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static SettingError ColumnCount(int columns, string columnNames)
    {
        return new ColumnCountError(columns, columnNames);
    }

    /// <summary>
    ///     Creates the error for an id that the script already added.
    /// </summary>
    /// <param name="id">The id.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static SettingError DuplicateId(string id)
    {
        return new DuplicateIdError(id);
    }

    /// <summary>
    ///     Creates the error for a setting whose parent the script didn't add before it.
    /// </summary>
    /// <param name="id">The id of the setting.</param>
    /// <param name="parent">The id of the parent.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static SettingError UnknownParent(string id, string parent)
    {
        return new UnknownParentError(id, parent);
    }

    /// <summary>
    ///     Creates the error for a table cell of the wrong type.
    /// </summary>
    /// <param name="row">The row, counted from 1.</param>
    /// <param name="column">The name of the column.</param>
    /// <param name="expectedType">The name of the type the column takes.</param>
    /// <param name="actualType">The name of the type of the cell.</param>
    /// <returns>
    ///     The error.
    /// </returns>
    public static SettingError WrongCell(int row, string column, string expectedType, string actualType)
    {
        return new WrongCellError(row, column, expectedType, actualType);
    }
}

file sealed record ColumnCountError(
    int Columns,
    string ColumnNames) : SettingError
{
    public override string Message => SR.FormatSettingColumnCount(Columns, ColumnNames);
}

file sealed record DuplicateIdError(
    string Id) : SettingError
{
    public override string Message => SR.FormatSettingDuplicateId(Id);
}

file sealed record UnknownParentError(
    string Id,
    string Parent) : SettingError
{
    public override string Message => SR.FormatSettingUnknownParent(Id, Parent);
}

file sealed record WrongCellError(
    int Row,
    string Column,
    string ExpectedType,
    string ActualType) : SettingError
{
    public override string Message => SR.FormatSettingWrongCell(Row, Column, ExpectedType, ActualType);
}
