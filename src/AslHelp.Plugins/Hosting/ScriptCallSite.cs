namespace AslHelp.Plugins.Hosting;

/// <summary>
///     Represents the place in a script that called the plugin.
/// </summary>
/// <param name="Action">The action of the script, like <c>startup</c>. It's <c>unknown</c> outside of an action.</param>
/// <param name="Line">The line in the script file or 0 outside of an action.</param>
internal readonly record struct ScriptCallSite(
    string Action,
    int Line);
