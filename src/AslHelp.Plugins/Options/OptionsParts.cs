using AslHelp.Options;
using AslHelp.Plugins.Errors;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace AslHelp.Plugins.Options;

/// <summary>
///     Represents the options parts of a plugin, which read 1 flat options object together.
/// </summary>
/// <remarks>
///     Each part reads the root keys that its options type declares. <see cref="OptionsReader"/> fails on a key that isn't
///     an option at any depth and skips the <c>$schema</c> key of a file.
/// </remarks>
internal sealed class OptionsParts
{
    private static readonly OptionsReaderSettings _objectSettings = new(
        new JsonSerializerOptions(OptionsReaderSettings.Default.Json) { PropertyNameCaseInsensitive = true });

    private static readonly JsonSerializerOptions _schemaOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        NewLine = "\n",
        WriteIndented = true,
    };

    private readonly List<IOptionsPart> _parts = [];

    /// <summary>
    ///     Adds a part.
    /// </summary>
    /// <remarks>
    ///     A root key of the part that is a key of another part fails the 1st read and <see cref="RenderSchema"/>.
    /// </remarks>
    /// <param name="part">The part.</param>
    public void Add(IOptionsPart part)
    {
        _parts.Add(part);
    }

    /// <summary>
    ///     Reads the defaults of every part.
    /// </summary>
    /// <returns>
    ///     A failure when the defaults of a part don't pass its checks.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     A root key of a part is a key of another part.
    /// </exception>
    public Result ReadDefaults()
    {
        return Read(OptionsReaderSettings.Default, OptionsSource.Json("{}", SR.OptionsDefaultsSource));
    }

    /// <summary>
    ///     Reads every part from an options file.
    /// </summary>
    /// <remarks>
    ///     The file is JSON with comments and trailing commas. A key like <c>"unreal:version"</c> sets <c>version</c> inside
    ///     <c>unreal</c>.
    /// </remarks>
    /// <param name="folder">The full path of the folder that a relative path starts in.</param>
    /// <param name="relativePath">The path of the file, relative to <paramref name="folder"/>.</param>
    /// <returns>
    ///     A failure when the path is invalid or the file doesn't exist, doesn't read or has invalid options.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     A root key of a part is a key of another part.
    /// </exception>
    public Result ReadFile(string folder, string relativePath)
    {
        string path;
        try
        {
            path = Path.GetFullPath(Path.Combine(folder, relativePath));
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
        {
            return OptionsError.Invalid(relativePath, ex.Message);
        }

        if (!File.Exists(path))
        {
            return OptionsError.FileNotFound(path);
        }

        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return OptionsError.Invalid(path, ex.Message);
        }

        return Read(OptionsReaderSettings.Default, OptionsSource.Json(text, path));
    }

    /// <summary>
    ///     Reads every part from the public properties of an object, like an anonymous object or a dictionary.
    /// </summary>
    /// <remarks>
    ///     A property matches its key in any letter case. The keys of a dictionary inside an option, like the setting ids,
    ///     stay exact.
    /// </remarks>
    /// <param name="options">The object.</param>
    /// <returns>
    ///     A failure when the object has invalid options or can't have options, like a delegate.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     A root key of a part is a key of another part.
    /// </exception>
    public Result ReadObject(object options)
    {
        if (options is Delegate)
        {
            return OptionsError.NotOptions(options.GetType().Name);
        }

        JsonElement root;
        try
        {
            root = JsonSerializer.SerializeToElement(options, options.GetType());
        }
        catch (Exception ex) when (ex is InvalidOperationException or JsonException or NotSupportedException)
        {
            return OptionsError.Invalid(SR.OptionsObjectSource, ex.Message);
        }

        if (root.ValueKind is not JsonValueKind.Object)
        {
            return OptionsError.NotOptions(options.GetType().Name);
        }

        return Read(_objectSettings, OptionsSource.Json(root, SR.OptionsObjectSource));
    }

    /// <summary>
    ///     Renders the JSON schema of the options file, with the options of every part.
    /// </summary>
    /// <returns>
    ///     The schema, indented, with LF line endings.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     A root key of a part is a key of another part.
    /// </exception>
    public string RenderSchema()
    {
        return OptionsSchemaExporter.Export(OptionsTypes(), SR.OptionsSchemaTitle).ToJsonString(_schemaOptions) + "\n";
    }

    // Read every part before the 1st commit, so a failure leaves every part as it was.
    private Result Read(
        OptionsReaderSettings settings,
        OptionsSource source)
    {
        if (!OptionsReader.Read(settings, OptionsTypes(), source).TryUnwrap(out var values, out var error))
        {
            return error;
        }

        for (int i = 0; i < _parts.Count; i++)
        {
            _parts[i].Commit(values[i]);
        }

        return Result.Ok();
    }

    private Type[] OptionsTypes()
    {
        return [.. _parts.Select(static part => part.OptionsType)];
    }
}
