using AslHelp.Plugins.Settings;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

namespace AslHelp.Plugins.Tests.Settings;

[SuppressMessage("Performance", "CA1814:Prefer jagged arrays over multidimensional", Justification = "Scripts pass tables.")]
public sealed class SettingsBuilderTests
{
    private FakeScriptHost _host = new();
    private FakePlugin? _plugin;

    [SetUp]
    public void SetUp()
    {
        _host = new();
        _plugin = new(_host);
    }

    // A dictionary maps id to label and every setting starts enabled at the top level.
    [Test]
    public void SettingsAdd_WithADictionary_AddsEachIdEnabled()
    {
        _plugin!.Initialize();

        _plugin.Settings.Add(new Dictionary<string, string> { { "start", "Start" }, { "boss", "Boss" } });

        Assert.That(_host.Settings, Is.EqualTo(
        [
            new Setting("start", "Start", null, true, null),
            new Setting("boss", "Boss", null, true, null),
        ]));
    }

    // The 5 columns are id, enabled, label, parent and toolTip.
    [Test]
    public void SettingsAdd_WithATableOf5Columns_AddsParentEnabledAndToolTip()
    {
        _plugin!.Initialize();

        _plugin.Settings.Add(new object?[,]
        {
            { "splits", true, "Splits", null, null },
            { "boss", false, "Boss", "splits", "tip" },
        });

        Assert.That(_host.Settings, Is.EqualTo(
        [
            new Setting("splits", "Splits", null, true, null),
            new Setting("boss", "Boss", "splits", false, "tip"),
        ]));
    }

    // The 3 columns are id, enabled and parent, so the label is the id.
    [Test]
    public void SettingsAdd_WithATableOf3Columns_UsesTheIdAsLabel()
    {
        _plugin!.Initialize();

        _plugin.Settings.Add(new object?[,] { { "splits", true, null }, { "boss", false, "splits" } });

        Assert.That(_host.Settings, Is.EqualTo(
        [
            new Setting("splits", "splits", null, true, null),
            new Setting("boss", "boss", "splits", false, null),
        ]));
    }

    // The 4 columns are id, enabled, label and parent.
    [Test]
    public void SettingsAdd_WithATableOf4Columns_AddsEnabledLabelAndParent()
    {
        _plugin!.Initialize();

        _plugin.Settings.Add(new object?[,] { { "splits", true, "Splits", null }, { "boss", false, "Boss", "splits" } });

        Assert.That(_host.Settings, Is.EqualTo(
        [
            new Setting("splits", "Splits", null, true, null),
            new Setting("boss", "Boss", "splits", false, null),
        ]));
    }

    // 1 column is the id and the label.
    [Test]
    public void SettingsAdd_WithATableOf1Column_UsesTheIdAsLabel()
    {
        _plugin!.Initialize();

        _plugin.Settings.Add(new object?[,] { { "boss" } });

        Assert.That(_host.Settings, Is.EqualTo([new Setting("boss", "boss", null, true, null)]));
    }

    // new[,] { { "a", "A" } } is a string[,] in a script, which converts to object[,] through dynamic.
    [Test]
    public void SettingsAdd_WithAStringTable_Works()
    {
        _plugin!.Initialize();
        dynamic settings = _plugin.Settings;

        settings.Add(new[,] { { "a", "A" } });

        Assert.That(_host.Settings, Is.EqualTo([new Setting("a", "A", null, true, null)]));
    }

    // The message lists the rows of each width, so the author sees which column to drop.
    [Test]
    public void SettingsAdd_With6Columns_ThrowsWithTheColumns()
    {
        _plugin!.Initialize();

        Assert.That(
            () => _plugin.Settings.Add(new object?[,] { { "boss", true, "Boss", null, null, 1 } }),
            Throws.ArgumentException.With.Message.Contains("(id), (id, label), (id, enabled, parent), (id, enabled, label, parent), (id, enabled, label, parent, toolTip)"));
    }

    // The message points at the cell, rows counted from 1.
    [Test]
    public void SettingsAdd_WithANumberAsLabel_ThrowsWithTheRowAndTheColumn()
    {
        _plugin!.Initialize();

        Assert.That(
            () => _plugin.Settings.Add(new object?[,] { { "start", "Start" }, { "boss", 5 } }),
            Throws.ArgumentException.With.Message.Contains("row 2").And.Message.Contains("label"));
        Assert.That(_host.Settings, Is.Empty);
    }

    // LiveSplit needs the parent before the child.
    [Test]
    public void SettingsAdd_WithAnUnknownParent_ThrowsWithTheParent()
    {
        _plugin!.Initialize();

        Assert.That(
            () => _plugin.Settings.Add(new object?[,] { { "boss", true, "Boss", "splits" }, { "splits", true, "Splits", null } }),
            Throws.ArgumentException.With.Message.Contains("boss").And.Message.Contains("splits"));
    }

    // Ids are unique across the calls and the settings option.
    [Test]
    public void SettingsAdd_TheSameIdTwice_ThrowsWithTheId()
    {
        _plugin!.Initialize(new { settings = new Dictionary<string, object> { { "boss", new { label = "Boss" } } } });

        Assert.That(
            () => _plugin.Settings.Add(new Dictionary<string, string> { { "boss", "Boss" } }),
            Throws.ArgumentException.With.Message.Contains("boss"));
    }

    // LiveSplit reads the settings of a script after startup {}.
    [Test]
    public void SettingsAdd_InInit_ThrowsWithTheAction()
    {
        _plugin!.Initialize();
        _host.CurrentAction = "init";

        Assert.That(
            () => _plugin.Settings.Add(new Dictionary<string, string> { { "boss", "Boss" } }),
            Throws.InvalidOperationException.With.Message.EqualTo("Settings.Add() only works in startup {}, not in init."));
    }

    // The tree reaches LiveSplit parent first and a node without a label shows its id.
    [Test]
    public void Initialize_WithASettingsTree_AddsParentsBeforeChildren()
    {
        _plugin!.Initialize(new
        {
            settings = new Dictionary<string, object>
            {
                { "splits", new { children = new Dictionary<string, object> { { "boss", new { enabled = false, toolTip = "tip" } } } } },
            },
        });

        Assert.That(_host.Settings, Is.EqualTo(
        [
            new Setting("splits", "splits", null, true, null),
            new Setting("boss", "boss", "splits", false, "tip"),
        ]));
    }

    // A table without rows adds nothing and doesn't fail.
    [Test]
    public void SettingsAdd_WithAnEmptyTable_AddsNothing()
    {
        _plugin!.Initialize();

        _plugin.Settings.Add(new object?[0, 2]);

        Assert.That(_host.Settings, Is.Empty);
    }

    // A table without columns doesn't have an id.
    [Test]
    public void SettingsAdd_With0Columns_ThrowsWithTheColumns()
    {
        _plugin!.Initialize();

        Assert.That(
            () => _plugin.Settings.Add(new object?[1, 0]),
            Throws.ArgumentException.With.Message.Contains("not 0").And.Message.Contains("(id, label)"));
    }

    // Every row needs an id, so a null id points at its cell.
    [Test]
    public void SettingsAdd_WithANullId_ThrowsWithTheRowAndTheColumn()
    {
        _plugin!.Initialize();

        Assert.That(
            () => _plugin.Settings.Add(new object?[,] { { null, "Boss" } }),
            Throws.ArgumentException.With.Message.EqualTo("Settings.Add() row 1: id has to be String, not null."));
    }

    // A string in the enabled column is a typo of true or false.
    [Test]
    public void SettingsAdd_WithAStringAsEnabled_ThrowsWithTheTypes()
    {
        _plugin!.Initialize();

        Assert.That(
            () => _plugin.Settings.Add(new object?[,] { { "boss", "false", "Boss", null } }),
            Throws.ArgumentException.With.Message.EqualTo("Settings.Add() row 1: enabled has to be Boolean, not String."));
    }

    // A null label in a dictionary shows the id.
    [Test]
    public void SettingsAdd_WithANullLabel_UsesTheId()
    {
        _plugin!.Initialize();

        _plugin.Settings.Add(new Dictionary<string, string> { { "boss", null! } });

        Assert.That(_host.Settings, Is.EqualTo([new Setting("boss", "boss", null, true, null)]));
    }

    // A parent of an earlier call counts as existing.
    [Test]
    public void SettingsAdd_WithTheParentInAnEarlierCall_AddsTheChild()
    {
        _plugin!.Initialize();

        _plugin.Settings.Add(new object?[,] { { "splits" } });
        _plugin.Settings.Add(new object?[,] { { "boss", true, "Boss", "splits" } });

        Assert.That(_host.Settings[1], Is.EqualTo(new Setting("boss", "Boss", "splits", true, null)));
    }

    // A parent the script added with settings.Add of LiveSplit counts as existing, like in a script that moves to the plugin.
    [Test]
    public void SettingsAdd_WithAParentOfTheScript_AddsTheChild()
    {
        _plugin!.Initialize();
        _host.Settings.Add(new Setting("extras", "Extras", null, false, null));

        _plugin.Settings.Add(new object?[,] { { "secret", true, "Secret", "extras" } });

        Assert.That(_host.Settings[1], Is.EqualTo(new Setting("secret", "Secret", "extras", true, null)));
    }

    // An id the script added with settings.Add of LiveSplit fails before LiveSplit throws its own error.
    [Test]
    public void SettingsAdd_WithAnIdOfTheScript_ThrowsWithTheId()
    {
        _plugin!.Initialize();
        _host.Settings.Add(new Setting("boss", "Boss", null, true, null));

        Assert.That(
            () => _plugin.Settings.Add(new Dictionary<string, string> { { "boss", "Boss" } }),
            Throws.ArgumentException.With.Message.EqualTo("Setting boss already exists."));
    }

    // A setting can't be its own parent, because LiveSplit needs the parent first.
    [Test]
    public void SettingsAdd_WithItselfAsParent_ThrowsWithTheId()
    {
        _plugin!.Initialize();

        Assert.That(
            () => _plugin.Settings.Add(new object?[,] { { "boss", true, "Boss", "boss" } }),
            Throws.ArgumentException.With.Message.EqualTo("Can't add setting boss. Its parent boss doesn't exist yet."));
    }

    // A duplicate in the last row fails before the 1st row reaches LiveSplit.
    [Test]
    public void SettingsAdd_WithADuplicateInTheLastRow_AddsNothing()
    {
        _plugin!.Initialize();

        Assert.That(
            () => _plugin.Settings.Add(new object?[,] { { "a" }, { "b" }, { "a" } }),
            Throws.ArgumentException.With.Message.EqualTo("Setting a already exists."));
        Assert.That(_host.Settings, Is.Empty);
    }

    // Ids are case-sensitive like settings["id"] of LiveSplit.
    [Test]
    public void SettingsAdd_WithIdsThatDifferInCase_AddsBoth()
    {
        _plugin!.Initialize();

        _plugin.Settings.Add(new object?[,] { { "boss" }, { "Boss" } });

        Assert.That(_host.Settings, Has.Count.EqualTo(2));
    }

    // 10000 rows reach LiveSplit in the order of the table.
    [Test]
    public void SettingsAdd_WithAHugeTable_KeepsTheOrder()
    {
        object?[,] table = new object?[10000, 1];
        for (int i = 0; i < 10000; i++)
        {
            table[i, 0] = "s" + (9999 - i);
        }

        _plugin!.Initialize();

        _plugin.Settings.Add(table);

        Assert.That(_host.Settings.Select(static setting => setting.Id), Is.EqualTo(table.Cast<string>()));
    }

    // A child id that is also an id of another branch fails and the tree adds nothing.
    [Test]
    public void Initialize_WithTheSameIdIn2Branches_ThrowsAndAddsNothing()
    {
        var options = new
        {
            settings = new Dictionary<string, object>
            {
                { "boss", new { } },
                { "splits", new { children = new Dictionary<string, object> { { "boss", new { } } } } },
            },
        };

        Assert.That(() => _plugin!.Initialize(options), Throws.InvalidOperationException.With.Message.EqualTo("Setting boss already exists."));
        Assert.That(_host.Settings, Is.Empty);
    }

    // Settings throws before Initialize, like every other member.
    [Test]
    public void Settings_BeforeInitialize_ThrowsWithInitialize()
    {
        Assert.That(() => _plugin!.Settings, Throws.InvalidOperationException.With.Message.Contains("Initialize()"));
    }
}
