using AslHelp.Options.Binding;
using AslHelp.Options.Schema;
using AslHelp.Plugins.Errors;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AslHelp.Plugins.Options;

/// <summary>
///     Represents the options parts of a plugin, which bind 1 flat options object together.
/// </summary>
/// <remarks>
///     Each part binds the root keys that its options type declares. A root key that isn't in any part fails. The binder of
///     Shared checks the keys of every nested object.
/// </remarks>
internal sealed class OptionsParts
{
    private const string SchemaKey = "$schema";

    private static readonly JsonDocumentOptions _jsonc = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip,
    };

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
    /// <param name="part">The part.</param>
    /// <exception cref="InvalidOperationException">
    ///     A root key of the part is a key of another part.
    /// </exception>
    public void Add(IOptionsPart part)
    {
        foreach (var member in OptionsContract.GetMembers(part.OptionsType))
        {
            if (PartOf(member.Key) is { } other)
            {
                throw new InvalidOperationException(SR.FormatOptionsKeyTaken(member.Key, part.OptionsType.Name, other.OptionsType.Name));
            }
        }

        _parts.Add(part);
    }

    /// <summary>
    ///     Binds every part to its defaults.
    /// </summary>
    /// <returns>
    ///     A failure when the defaults of a part don't pass its checks.
    /// </returns>
    public Result BindDefaults()
    {
        using var empty = JsonDocument.Parse("{}");

        return Bind(empty.RootElement, SR.OptionsDefaultsSource, SR.OptionsDefaultsSubject);
    }

    /// <summary>
    ///     Binds every part to an options file.
    /// </summary>
    /// <remarks>
    ///     The file is JSON with comments and trailing commas. The binder skips its <c>$schema</c> key. A key like
    ///     <c>"unreal:version"</c> sets <c>version</c> inside <c>unreal</c>.
    /// </remarks>
    /// <param name="folder">The full path of the folder that a relative path starts in.</param>
    /// <param name="relativePath">The path of the file, relative to <paramref name="folder"/>.</param>
    /// <returns>
    ///     A failure when the path is invalid or the file doesn't exist, doesn't parse or doesn't bind.
    /// </returns>
    public Result BindFile(string folder, string relativePath)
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

        try
        {
            var document = JsonNode.Parse(File.ReadAllText(path), documentOptions: _jsonc);
            ColonKeys.Expand(document);

            return Bind(JsonSerializer.SerializeToElement(document), path, SR.OptionsFileSubject);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            return OptionsError.Invalid(path, ex.Message);
        }
    }

    /// <summary>
    ///     Binds every part to the public properties of an object, like an anonymous object or a dictionary.
    /// </summary>
    /// <param name="options">The object.</param>
    /// <returns>
    ///     A failure when the object doesn't bind or can't have options, like a delegate.
    /// </returns>
    public Result BindObject(object options)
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
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            return OptionsError.Invalid(SR.OptionsObjectSource, ex.Message);
        }

        if (root.ValueKind is not JsonValueKind.Object)
        {
            return OptionsError.NotOptions(options.GetType().Name);
        }

        return Bind(root, SR.OptionsObjectSource, SR.OptionsObjectSubject);
    }

    /// <summary>
    ///     Renders the JSON schema of the options file, with the options of every part.
    /// </summary>
    /// <returns>
    ///     The schema, indented, with LF line endings.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    ///     A part writes a schema key with another value than the 1st part.
    /// </exception>
    public string RenderSchema()
    {
        var schema = OptionsSchemaExporter.Export(_parts[0].OptionsType, SR.OptionsSchemaTitle, allowColonKeys: true);

        foreach (var part in _parts.Skip(1))
        {
            Merge(schema, OptionsSchemaExporter.Export(part.OptionsType, SR.OptionsSchemaTitle, allowColonKeys: true), part.OptionsType);
        }

        return schema.ToJsonString(_schemaOptions) + "\n";
    }

    // Merge objects by key and append arrays, so the properties, the required list and the conditions of every part reach
    // the schema. Skip a value both parts write, like the $schema property.
    private static void Merge(JsonObject target, JsonObject source, Type optionsType)
    {
        foreach (var pair in source.ToArray())
        {
            _ = source.Remove(pair.Key);

            switch (target[pair.Key], pair.Value)
            {
                case (null, var value):
                {
                    target[pair.Key] = value;
                    break;
                }
                case (JsonObject targetObject, JsonObject sourceObject):
                {
                    Merge(targetObject, sourceObject, optionsType);
                    break;
                }
                case (JsonArray targetArray, JsonArray sourceArray):
                {
                    var items = sourceArray.ToArray();
                    sourceArray.Clear();
                    foreach (var item in items)
                    {
                        targetArray.Add(item);
                    }

                    break;
                }
                case var (targetValue, value) when JsonNode.DeepEquals(targetValue, value):
                {
                    break;
                }
                default:
                {
                    throw new InvalidOperationException(SR.FormatOptionsSchemaConflict(pair.Key, optionsType.Name));
                }
            }
        }
    }

    // Bind every part before the 1st commit, so a failure leaves every part as it was.
    private Result Bind(JsonElement root, string source, string subject)
    {
        if (root.ValueKind is not JsonValueKind.Object)
        {
            return OptionsError.NotAnObject(source);
        }

        string[] keys = [.. root.EnumerateObject().Select(static property => property.Name)];
        foreach (string key in keys)
        {
            if (key != SchemaKey && PartOf(key) is null)
            {
                return OptionsError.UnknownKey(source, key, string.Join(", ", _parts.SelectMany(KeysOf)));
            }
        }

        object[] values = new object[_parts.Count];

        try
        {
            for (int i = 0; i < _parts.Count; i++)
            {
                var part = _parts[i];
                values[i] = part.Bind(root, subject, [.. keys.Where(key => PartOf(key) != part)]);
            }
        }
        catch (JsonException ex)
        {
            return OptionsError.Invalid(source, ex.Message);
        }

        for (int i = 0; i < _parts.Count; i++)
        {
            _parts[i].Commit(values[i]);
        }

        return Result.Ok();
    }

    private static IEnumerable<string> KeysOf(IOptionsPart part)
    {
        return OptionsContract.GetMembers(part.OptionsType).Select(static member => member.Key);
    }

    private IOptionsPart? PartOf(string key)
    {
        return _parts.Find(part => OptionsContract.TryGetMember(part.OptionsType, key, out _));
    }
}
