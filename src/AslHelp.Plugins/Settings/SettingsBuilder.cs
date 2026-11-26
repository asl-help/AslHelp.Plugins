using AslHelp.Plugins.Errors;
using AslHelp.Plugins.Hosting;
using AslHelp.Plugins.Options;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace AslHelp.Plugins.Settings;

/// <summary>
///     Adds settings to the settings of a script. Use it in <c>startup {}</c>.
/// </summary>
/// <remarks>
///     A script reads a setting with <c>settings["id"]</c> of LiveSplit, like a setting it added itself.
/// </remarks>
[SuppressMessage("Performance", "CA1814:Prefer jagged arrays over multidimensional", Justification = "A script writes a table with rows.")]
public sealed class SettingsBuilder
{
    // List the columns of a table by its column count, so a row of each width reads like the settings of asl-help always did.
    private static readonly string[][] _layouts =
    [
        ["id"],
        ["id", "label"],
        ["id", "enabled", "parent"],
        ["id", "enabled", "label", "parent"],
        ["id", "enabled", "label", "parent", "toolTip"],
    ];

    private readonly IScriptHost _scriptHost;

    /// <summary>
    ///     Initializes a new instance of the <see cref="SettingsBuilder"/> class.
    /// </summary>
    /// <param name="scriptHost">The script runtime that gets the settings.</param>
    internal SettingsBuilder(IScriptHost scriptHost)
    {
        _scriptHost = scriptHost;
    }

    /// <summary>
    ///     Adds 1 enabled top-level setting per entry, in order.
    /// </summary>
    /// <param name="settings">The labels of the settings by id.</param>
    /// <exception cref="ArgumentException">
    ///     An id already exists.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="settings"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The call isn't in <c>startup {}</c>.
    /// </exception>
    public void Add(Dictionary<string, string> settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ThrowIfNotInStartup();

        List<Setting> rows = [];
        foreach (var pair in settings)
        {
            rows.Add(new(pair.Key, pair.Value ?? pair.Key, null, true, null));
        }

        ThrowIfFailed(Add(rows));
    }

    /// <summary>
    ///     Adds 1 setting per row, in order.
    /// </summary>
    /// <remarks>
    ///     A row has (id), (id, label), (id, enabled, parent), (id, enabled, label, parent) or (id, enabled, label, parent, toolTip).
    ///     A missing or <see langword="null"/> label is the id and a missing enabled is <see langword="true"/>.
    /// </remarks>
    /// <param name="table">The rows.</param>
    /// <exception cref="ArgumentException">
    ///     The table doesn't have 1 to 5 columns, a cell has the wrong type, an id already exists or a parent doesn't exist.
    /// </exception>
    /// <exception cref="ArgumentNullException">
    ///     <paramref name="table"/> is <see langword="null"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">
    ///     The call isn't in <c>startup {}</c>.
    /// </exception>
    public void Add(object?[,] table)
    {
        ArgumentNullException.ThrowIfNull(table);
        ThrowIfNotInStartup();

        if (!Read(table).TryUnwrap(out var rows, out var error))
        {
            throw new ArgumentException(error.Message);
        }

        ThrowIfFailed(Add(rows));
    }

    /// <summary>
    ///     Adds the settings of the <c>settings</c> option, every parent before its children.
    /// </summary>
    /// <param name="tree">The settings by id.</param>
    /// <returns>
    ///     A failure when an id already exists.
    /// </returns>
    internal Result Add(Dictionary<string, SettingOptions> tree)
    {
        List<Setting> rows = [];
        Flatten(tree, null, rows);

        return Add(rows);
    }

    // Check every row before the 1st add, so a failure doesn't leave half of the rows in LiveSplit. Check the settings
    // of LiveSplit too, because the script can add a setting itself.
    private Result Add(List<Setting> rows)
    {
        HashSet<string> added = [with(StringComparer.Ordinal)];
        foreach (var row in rows)
        {
            if (added.Contains(row.Id) || _scriptHost.HasSetting(row.Id))
            {
                return SettingError.DuplicateId(row.Id);
            }

            if (row.Parent is { } parent && !added.Contains(parent) && !_scriptHost.HasSetting(parent))
            {
                return SettingError.UnknownParent(row.Id, parent);
            }

            _ = added.Add(row.Id);
        }

        foreach (var row in rows)
        {
            _scriptHost.AddSetting(row);
        }

        return Result.Ok();
    }

    private static void Flatten(Dictionary<string, SettingOptions> tree, string? parent, List<Setting> rows)
    {
        foreach (var pair in tree)
        {
            // Read a JSON null as a setting with the defaults, like an empty object.
            var node = pair.Value ?? new();
            rows.Add(new(pair.Key, node.Label ?? pair.Key, parent, node.Enabled, node.ToolTip));
            Flatten(node.Children, pair.Key, rows);
        }
    }

    private static Result<List<Setting>> Read(object?[,] table)
    {
        int columns = table.GetLength(1);
        if (columns is < 1 or > 5)
        {
            return SettingError.ColumnCount(columns, string.Join(", ", Array.ConvertAll(_layouts, static layout => $"({string.Join(", ", layout)})")));
        }

        string[] layout = _layouts[columns - 1];
        List<Setting> rows = [];
        for (int row = 0; row < table.GetLength(0); row++)
        {
            if (!ReadRow(table, row, layout).TryUnwrap(out var setting, out var error))
            {
                return error;
            }

            rows.Add(setting);
        }

        return rows;
    }

    private static Result<Setting> ReadRow(object?[,] table, int row, string[] layout)
    {
        if (table[row, 0] is not string id)
        {
            return WrongCell(row, "id", typeof(string), table[row, 0]);
        }

        if (!Cell(table, row, layout, "label", id).TryUnwrap(out var label, out var error)
            || !Cell<string?>(table, row, layout, "parent", null).TryUnwrap(out var parent, out error)
            || !Cell(table, row, layout, "enabled", true).TryUnwrap(out var enabled, out error)
            || !Cell<string?>(table, row, layout, "toolTip", null).TryUnwrap(out var toolTip, out error))
        {
            return error;
        }

        return new Setting(id, label, parent, enabled, toolTip);
    }

    // Read a column the layout doesn't have and a null cell as the fallback.
    private static Result<T> Cell<T>(object?[,] table, int row, string[] layout, string column, T fallback)
    {
        int index = Array.IndexOf(layout, column);

        return (index < 0 ? null : table[row, index]) switch
        {
            null => fallback,
            T typed => typed,
            var cell => WrongCell(row, column, typeof(T), cell),
        };
    }

    private static SettingError WrongCell(int row, string column, Type expected, object? cell)
    {
        return SettingError.WrongCell(row + 1, column, expected.Name, cell?.GetType().Name ?? "null");
    }

    private static void ThrowIfFailed(Result result)
    {
        if (result.IsErr)
        {
            throw new ArgumentException(result.Error.Message);
        }
    }

    private void ThrowIfNotInStartup()
    {
        string action = _scriptHost.CurrentAction;
        if (action != "startup")
        {
            throw new InvalidOperationException(SR.FormatSettingsOutsideStartup(action));
        }
    }
}
