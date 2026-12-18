using NUnit.Framework;
using System.Linq;
using System.Reflection;

namespace AslHelp.Plugins.Plain.Tests;

public sealed class PluginTests
{
    private static readonly string[] _constructorOnly = ["Void .ctor()"];

    // The plugin only adds its constructor, so a script gets exactly the members of the base.
    [Test]
    public void Plugin_PublicMembers_AreOnlyTheConstructor()
    {
        var type = typeof(Plugin);
        string[] declared =
        [
            .. type.GetMembers(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public)
                .Select(static member => member.ToString()),
        ];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(type.Namespace, Is.Null);
            Assert.That(type.IsSealed, Is.True);
            Assert.That(type.BaseType, Is.EqualTo(typeof(PluginBase)));
            Assert.That(declared, Is.EquivalentTo(_constructorOnly));
        }
    }
}
