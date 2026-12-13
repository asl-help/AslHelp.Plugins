using AslHelp.Logging;
using AslHelp.Plugins.Logging;
using NUnit.Framework;
using System.Collections.Generic;
using System.Linq;

namespace AslHelp.Plugins.Tests.Logging;

public sealed class LabeledSinkTests
{
    // An empty message still gets the label, so the line shows who wrote it.
    [Test]
    public void Write_AnEmptyMessage_WritesTheLabel()
    {
        RecordingSink sink = new();
        using LabeledSink labeled = new("Game", sink);

        labeled.Write(new LogEvent(LogLevel.Information, "", "", "", 0));

        Assert.That(sink.Messages, Is.EqualTo(["[Game] "]));
    }

    // The label goes in front of the message once, so a message of several lines keeps its line breaks.
    [Test]
    public void Write_AMessageOfSeveralLines_PutsTheLabelInFrontOnce()
    {
        RecordingSink sink = new();
        using LabeledSink labeled = new("Game", sink);

        labeled.Write(new LogEvent(LogLevel.Information, "a\nb\r\nc", "", "", 0));

        Assert.That(sink.Messages, Is.EqualTo(["[Game] a\nb\r\nc"]));
    }

    // An empty label writes empty brackets.
    [Test]
    public void Write_AnEmptyLabel_WritesEmptyBrackets()
    {
        RecordingSink sink = new();
        using LabeledSink labeled = new("", sink);

        labeled.Write(new LogEvent(LogLevel.Information, "hp: 5", "", "", 0));

        Assert.That(sink.Messages, Is.EqualTo(["[] hp: 5"]));
    }

    // The level, the place, the indent and the time of the line stay as they are.
    [Test]
    public void Write_ALineWithAPlace_KeepsEverythingButTheMessage()
    {
        RecordingSink sink = new();
        using LabeledSink labeled = new("Game", sink);
        var line = new LogEvent(LogLevel.Warning, "hp: 5", "update", "Game.asl", 12) with { Indent = 2 };

        labeled.Write(line);

        Assert.That(sink.Events.Single(), Is.EqualTo(line with { Message = "[Game] hp: 5" }));
    }

    // 2 loggers write to 1 sink, so disposing either labeled sink leaves the sink behind it open for the other.
    [Test]
    public void Dispose_TwoLabeledSinksOnOneSink_LeavesTheSinkOpen()
    {
        RecordingSink sink = new();
        LabeledSink plugin = new("asl-help", sink);
        LabeledSink script = new("Game", sink);

        plugin.Dispose();
        script.Dispose();
        plugin.Write(new LogEvent(LogLevel.Information, "after", "", "", 0));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(sink.IsDisposed, Is.False);
            Assert.That(sink.Messages, Is.EqualTo(["[asl-help] after"]));
            Assert.That(plugin.MinimumLevel, Is.EqualTo(sink.MinimumLevel));
        }
    }
}

file sealed class RecordingSink : ILogSink
{
    public List<LogEvent> Events { get; } = [];

    public bool IsDisposed { get; private set; }

    public string[] Messages => [.. Events.Select(static logEvent => logEvent.Message)];

    public LogLevel MinimumLevel => LogLevel.Debug;

    public void Dispose()
    {
        IsDisposed = true;
    }

    public void Write(in LogEvent logEvent)
    {
        Events.Add(logEvent);
    }
}
