using AslHelp.Options.Binding;
using System;
using System.Text.Json;

namespace AslHelp.Plugins.Options;

/// <summary>
///     Provides the options of 1 part of a plugin, like the options of an engine.
/// </summary>
/// <remarks>
///     An engine plugin gets it from <c>AddOptions</c> in its constructor and reads <see cref="Value"/> after
///     <c>Initialize</c>. The options file and the options object of a script set every part through 1 flat object.
/// </remarks>
/// <typeparam name="TOptions">The options type, marked <c>[Options]</c>. Its root keys can't be keys of another part.</typeparam>
public sealed class OptionsPart<TOptions> : IOptionsPart
    where TOptions : class, new()
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="OptionsPart{TOptions}"/> class.
    /// </summary>
    internal OptionsPart()
    {
    }

    /// <summary>
    ///     Gets the options the script set, with the defaults of <typeparamref name="TOptions"/> for the rest.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     <c>Initialize</c> didn't run yet.
    /// </exception>
    public TOptions Value
    {
        get => field ?? throw new InvalidOperationException(SR.NotInitialized);
        private set;
    }

    Type IOptionsPart.OptionsType => typeof(TOptions);

    object IOptionsPart.Bind(JsonElement root, string subject, string[] otherKeys)
    {
        var options = OptionsBinder.Deserialize<TOptions>(root, otherKeys) ?? new();
        OptionsValidator.ValidateValues(options, subject);

        return options;
    }

    void IOptionsPart.Commit(object options)
    {
        Value = (TOptions)options;
    }
}
