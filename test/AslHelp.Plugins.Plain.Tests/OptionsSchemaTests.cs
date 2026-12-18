using AslHelp.Plugins.Tests;
using NUnit.Framework;
using System.IO;

namespace AslHelp.Plugins.Plain.Tests;

public sealed class OptionsSchemaTests
{
    // The plugin doesn't add options of its own, so a script points at the schema of the base. Write the new text next to the
    // tests on a mismatch, to copy it over.
    [Test]
    public void OptionsSchema_OfThePlugin_MatchesTheFileOfTheBase()
    {
        string folder = TestContext.CurrentContext.TestDirectory;
        string expected = File.ReadAllText(Path.Combine(folder, "plugin-options.schema.json")).Replace("\r\n", "\n");

        string actual = new Plugin(new FakeScriptHost()).RenderOptionsSchema();

        if (actual != expected)
        {
            string rendered = Path.Combine(folder, "plugin-options.schema.rendered.json");
            File.WriteAllText(rendered, actual);
            Assert.Fail($"schemas/plugin-options.schema.json is out of date, copy {rendered} over it.");
        }
    }
}
