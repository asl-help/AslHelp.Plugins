using AslHelp.Plugins.Members;
using System.Diagnostics.CodeAnalysis;

namespace AslHelp.Plugins.Tests.Sample;

/// <summary>
///     Provides the made-up engine to a script, like an engine plugin provides its roots and its containers of classes.
/// </summary>
public sealed class SampleSurface
{
    private readonly SampleObject _world;

    /// <summary>
    ///     Initializes a new instance of the <see cref="SampleSurface"/> class.
    /// </summary>
    /// <param name="world">The object that the root chain starts at.</param>
    internal SampleSurface(SampleObject world)
    {
        _world = world;
    }

    /// <summary>
    ///     Gets the objects of the world as a group, like <c>GetGroup().Player</c>.
    /// </summary>
    /// <returns>
    ///     The group.
    /// </returns>
    [SuppressMessage("Design", "CA1024:Use properties where appropriate", Justification = "Every engine plugin gets a container with a Get method.")]
    public SampleGroup GetGroup()
    {
        return new SampleGroup(_world);
    }

    /// <summary>
    ///     Gets the chain that starts at the world, like <c>GetRoot().Player.Health</c>.
    /// </summary>
    /// <returns>
    ///     The chain.
    /// </returns>
    [SuppressMessage("Design", "CA1024:Use properties where appropriate", Justification = "Every engine plugin gets a root with a Get method.")]
    public MemberChain GetRoot()
    {
        return new MemberChain(_world.Path);
    }
}
