using NUnit.Framework;
using System.Collections;
using System.Globalization;
using System.Linq;

namespace AslHelp.Plugins.Unreal.Tests;

public sealed class SRTests
{
    // Pin the full name, because ILRepack renames a 2nd SR with the same name and its lookup then fails. The resource
    // follows the root namespace and not the assembly name asl-help-unreal.
    [Test]
    public void ResourceName_IsUniqueToThisAssembly()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(typeof(SR).FullName, Is.EqualTo("AslHelp.Plugins.Unreal.SR"));
            Assert.That(typeof(SR).Assembly.GetManifestResourceNames(), Does.Contain("AslHelp.Plugins.Unreal.SR.resources"));
        }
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
