using AslHelp.Options;
using NUnit.Framework;
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AslHelp.Plugins.Tests;

public sealed class OptionsSchemaTests
{
    // Render the schema from the options types, so the file in the repo can't drift from the code. Write the new text
    // next to the tests on a mismatch, to copy it over.
    [Test]
    public void OptionsSchema_OfTheBase_MatchesTheFileInTheRepo()
    {
        string folder = TestContext.CurrentContext.TestDirectory;
        string expected = File.ReadAllText(Path.Combine(folder, "plugin-options.schema.json")).Replace("\r\n", "\n");

        string actual = new BasePlugin(new FakeScriptHost()).RenderOptionsSchema();

        if (actual != expected)
        {
            string rendered = Path.Combine(folder, "plugin-options.schema.rendered.json");
            File.WriteAllText(rendered, actual);
            Assert.Fail($"schemas/plugin-options.schema.json is out of date, copy {rendered} over it.");
        }
    }

    // The keys of an engine part sit next to the base keys and an editor can set $schema.
    [Test]
    public void OptionsSchema_WithAnEnginePart_HasItsKeys()
    {
        using var schema = JsonDocument.Parse(new FakePlugin(new FakeScriptHost()).RenderOptionsSchema());
        var properties = schema.RootElement.GetProperty("properties");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(properties.TryGetProperty("$schema", out _), Is.True);
            Assert.That(properties.TryGetProperty("gameName", out _), Is.True);
            Assert.That(properties.TryGetProperty("engineVersion", out _), Is.True);
            Assert.That(properties.GetProperty("engineBackend").GetProperty("enum").GetArrayLength(), Is.EqualTo(2));
            Assert.That(schema.RootElement.GetProperty("additionalProperties").GetBoolean(), Is.False);
        }
    }

    // The required list of an engine part reaches the root of the schema, not only its properties.
    [Test]
    public void OptionsSchema_WithARequiredEngineOption_ListsItAsRequired()
    {
        using var schema = JsonDocument.Parse(new RequiredPlugin(new FakeScriptHost()).RenderOptionsSchema());

        Assert.That(
            schema.RootElement.GetProperty("required").EnumerateArray().Select(static key => key.GetString()),
            Is.EqualTo(["engineVersion"]));
    }
}

file sealed class BasePlugin(
    FakeScriptHost scriptHost) : PluginBase(scriptHost);

file sealed class RequiredPlugin : PluginBase
{
    public RequiredPlugin(FakeScriptHost scriptHost)
        : base(scriptHost)
    {
        _ = AddOptions<RequiredOptions>();
    }
}

[Options]
file sealed class RequiredOptions
{
    [JsonRequired]
    public string EngineVersion { get; set; } = "";
}
