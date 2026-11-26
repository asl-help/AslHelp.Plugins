using AslHelp.Plugins.Tests;
using NUnit.Framework;
using System.IO;
using System.Text.Json;

namespace AslHelp.Plugins.Unreal.Tests;

public sealed class OptionsSchemaTests
{
    // Render the schema from the options types, so the file in the repo can't drift from the code. Write the new text
    // next to the tests on a mismatch, to copy it over.
    [Test]
    public void OptionsSchema_OfThePlugin_MatchesTheFileInTheRepo()
    {
        string folder = TestContext.CurrentContext.TestDirectory;
        string expected = File.ReadAllText(Path.Combine(folder, "unreal-plugin-options.schema.json")).Replace("\r\n", "\n");

        string actual = new Plugin(new FakeScriptHost()).RenderOptionsSchema();

        if (actual != expected)
        {
            string rendered = Path.Combine(folder, "unreal-plugin-options.schema.rendered.json");
            File.WriteAllText(rendered, actual);
            Assert.Fail($"schemas/unreal-plugin-options.schema.json is out of date, copy {rendered} over it.");
        }

        using var schema = JsonDocument.Parse(actual);
        var properties = schema.RootElement.GetProperty("properties").GetProperty("unreal").GetProperty("properties");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(properties.TryGetProperty("configuration", out _), Is.True);
            Assert.That(properties.TryGetProperty("guess", out _), Is.True);
            Assert.That(properties.TryGetProperty("profiles", out _), Is.True);
            Assert.That(properties.TryGetProperty("version", out _), Is.True);
            Assert.That(properties.TryGetProperty("profile", out _), Is.False);
        }
    }
}
