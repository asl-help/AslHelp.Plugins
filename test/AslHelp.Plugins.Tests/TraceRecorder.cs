using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace AslHelp.Plugins.Tests;

/// <summary>
///     Records the lines written through <see cref="Trace"/> until it's disposed.
/// </summary>
internal sealed class TraceRecorder : TraceListener
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="TraceRecorder"/> class and adds it to the trace listeners.
    /// </summary>
    public TraceRecorder()
    {
        Trace.Listeners.Add(this);
    }

    /// <summary>
    ///     Gets the recorded lines, in order.
    /// </summary>
    public List<(TraceEventType Type, string Line)> Lines { get; } = [];

    /// <summary>
    ///     Gets the text of the recorded lines, in order.
    /// </summary>
    public IEnumerable<string> Texts
    {
        get
        {
            foreach (var (_, line) in Lines)
            {
                yield return line;
            }
        }
    }

    /// <summary>
    ///     Finds the recorded lines that contain a label and cuts each so it starts at the label.
    /// </summary>
    /// <param name="label">The label.</param>
    /// <returns>
    ///     The cut lines with their types, in order.
    /// </returns>
    public (TraceEventType Type, string Text)[] LinesFrom(string label)
    {
        // Cut the level and the game name, so a test compares the text of the plugin.
        return
        [
            .. Lines
                .Where(line => line.Line.Contains(label))
                .Select(line => (line.Type, line.Line.Substring(line.Line.IndexOf(label, StringComparison.Ordinal)))),
        ];
    }

    // Record this overload, because Trace.TraceInformation(string) passes its line here with null arguments.
    /// <inheritdoc/>
    public override void TraceEvent(TraceEventCache? eventCache, string source, TraceEventType eventType, int id, string? message)
    {
        Lines.Add((eventType, message ?? ""));
    }

    /// <inheritdoc/>
    public override void Write(string? message)
    {
    }

    /// <inheritdoc/>
    public override void WriteLine(string? message)
    {
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        Trace.Listeners.Remove(this);
        base.Dispose(disposing);
    }
}
