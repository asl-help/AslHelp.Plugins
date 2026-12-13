using AslHelp.Logging;
using AslHelp.Plugins.Hosting;
using AslHelp.Plugins.Logging;
using LiveSplit.Model;

namespace AslHelp.Plugins.Timing;

/// <summary>
///     Shows the questions that switch the timing method of the timer, each kind once per plugin.
/// </summary>
/// <param name="scriptHost">The script runtime that shows the question and has the timer.</param>
/// <param name="log">The log that gets a line when the timing method changes.</param>
internal sealed class TimingAlerts(
    IScriptHost scriptHost,
    PluginLog log)
{
    private bool _gameTimeShown;
    private bool _loadlessShown;
    private bool _realTimeShown;

    /// <summary>
    ///     Shows the game time question.
    /// </summary>
    /// <param name="text">The question.</param>
    /// <param name="caption">The title of the question window.</param>
    public void AlertGameTime(string text, string caption)
    {
        Alert(ref _gameTimeShown, TimingMethod.GameTime, text, caption);
    }

    /// <summary>
    ///     Shows the game time question for a script that removes loads.
    /// </summary>
    /// <param name="text">The question.</param>
    /// <param name="caption">The title of the question window.</param>
    public void AlertLoadless(string text, string caption)
    {
        Alert(ref _loadlessShown, TimingMethod.GameTime, text, caption);
    }

    /// <summary>
    ///     Shows the real time question.
    /// </summary>
    /// <param name="text">The question.</param>
    /// <param name="caption">The title of the question window.</param>
    public void AlertRealTime(string text, string caption)
    {
        Alert(ref _realTimeShown, TimingMethod.RealTime, text, caption);
    }

    // Skip a timer that already uses the method without marking the question as shown, so a later switch back still gets it.
    private void Alert(ref bool shown, TimingMethod method, string text, string caption)
    {
        var timer = scriptHost.Timer;
        if (shown || timer.TimingMethod == method)
        {
            return;
        }

        shown = true;
        if (!scriptHost.Confirm(text, caption))
        {
            return;
        }

        timer.TimingMethod = method;
        log.Write(LogLevel.Information, "timing method: " + method);
    }
}
