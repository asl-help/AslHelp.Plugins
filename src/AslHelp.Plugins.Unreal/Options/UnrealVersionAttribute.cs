using AslHelp.Engines.Unreal;
using AslHelp.Options;
using System;
using System.Text.Json;

namespace AslHelp.Plugins.Unreal.Options;

/// <summary>
///     Marks a string option as an Unreal Engine version, like <c>4.27.2</c> or <c>2010-09</c>.
/// </summary>
/// <remarks>
///     Accepts the versions that <c>UnrealTarget.Detect</c> accepts, so a typo fails in <c>startup {}</c> and not on the 1st attach.
/// </remarks>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = false)]
internal sealed class UnrealVersionAttribute : OptionValidationAttribute
{
    /// <inheritdoc/>
    public override void Validate(object value, string origin, string path)
    {
        ArgumentNullException.ThrowIfNull(value);

        // Check the major like UnrealTarget.Detect, which takes a year for UDK and 4 or more for Unreal Engine 4 and 5.
        if (UnrealTarget.ParseVersion(value.ToString()) is not { } version || version.Parts[0] < 4)
        {
            throw new JsonException(SR.FormatVersionInvalid(origin, path, value));
        }
    }

    /// <inheritdoc/>
    public override void WriteSchema(Utf8JsonWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);

        writer.WriteStartObject();
        writer.WriteStartArray("type");
        writer.WriteStringValue("string");
        writer.WriteStringValue("null");
        writer.WriteEndArray();
        writer.WriteEndObject();
    }
}
