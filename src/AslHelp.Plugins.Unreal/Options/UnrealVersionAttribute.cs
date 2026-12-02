using AslHelp.Engines.Unreal;
using System;
using System.ComponentModel.DataAnnotations;

namespace AslHelp.Plugins.Unreal.Options;

/// <summary>
///     Marks a string option as an Unreal Engine version, like <c>4.27.2</c> or <c>3.8225</c> for a UDK build.
/// </summary>
/// <remarks>
///     Accepts what <c>UnrealTarget.ParseVersion</c> reads when its major and minor fit the rule of <c>UnrealTarget.Detect</c>, so a
///     major or a minor that the attach refuses fails in <c>startup {}</c>. <c>ParseVersion</c> reads every run of digits as 1 part and
///     skips the text between them, so text around the digits passes too.
/// </remarks>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = false)]
internal sealed class UnrealVersionAttribute : ValidationAttribute
{
    /// <inheritdoc/>
    protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
    {
        if (value is not string text)
        {
            return ValidationResult.Success;
        }

        // Take 3 for a UDK build and 4 or more for Unreal Engine 4 and 5, with a minor.
        return UnrealTarget.ParseVersion(text) is { Parts: { Count: >= 2 } parts } && parts[0] is >= 3 and < 2000
            ? ValidationResult.Success
            : new ValidationResult(SR.FormatVersionInvalid(text));
    }
}
