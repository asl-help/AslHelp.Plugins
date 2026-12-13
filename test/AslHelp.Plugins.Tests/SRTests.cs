using NUnit.Framework;
using System.Collections;
using System.Globalization;
using System.Linq;

namespace AslHelp.Plugins.Tests;

public sealed class SRTests
{
    // Pin the full name, because ILRepack renames a 2nd SR with the same name and its lookup then fails.
    [Test]
    public void ResourceName_IsUniqueToThisAssembly()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(typeof(SR).FullName, Is.EqualTo("AslHelp.Plugins.SR"));
            Assert.That(typeof(SR).Assembly.GetManifestResourceNames(), Does.Contain("AslHelp.Plugins.SR.resources"));
        }
    }

    [Test]
    public void Property_ReadsTheResource()
    {
        Assert.That(SR.InitializeTwice, Is.EqualTo("Initialize() already ran. Call it once, in startup {}."));
    }

    // The resource doubles the braces of an action, so the format method writes them once.
    [Test]
    public void FormatMethod_FillsThePlaceholders()
    {
        Assert.That(SR.FormatInitializeOutsideStartup("init"), Is.EqualTo("Initialize() only works in startup {}, not in init."));
    }

    // Read the neutral text, because the assembly doesn't ship a satellite for any culture.
    [Test]
    [SetUICulture("de-DE")]
    public void OtherUICulture_FallsBackToTheNeutralText()
    {
        Assert.That(SR.InitializeTwice, Is.EqualTo("Initialize() already ran. Call it once, in startup {}."));
    }

    [Test]
    public void EveryEntry_HasText()
    {
        var set = SR.ResourceManager.GetResourceSet(CultureInfo.InvariantCulture, createIfNotExists: true, tryParents: true);

        Assert.That(set, Is.Not.Null);

        var entries = set!.Cast<DictionaryEntry>().ToArray();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(entries, Is.Not.Empty);
            Assert.That(entries.Select(static entry => entry.Value as string), Has.None.Null.And.None.Empty);
        }
    }
}
