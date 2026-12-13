using AslHelp.Plugins.Members;

namespace AslHelp.Plugins.Tests.Sample;

/// <summary>
///     Provides the objects of a made-up container by name, like <c>group.Player</c>, the way an engine plugin gives the classes of a container.
/// </summary>
public sealed class SampleGroup : DynamicMembers
{
    private readonly SampleObject _world;

    /// <summary>
    ///     Initializes a new instance of the <see cref="SampleGroup"/> class.
    /// </summary>
    /// <param name="world">The object whose object members the group gives.</param>
    internal SampleGroup(SampleObject world)
    {
        _world = world;
    }

    /// <summary>
    ///     Gets the name of the group, which wins over an object called <c>Name</c>.
    /// </summary>
    public string Name => _world.Name;

    /// <summary>
    ///     Returns the name of the group.
    /// </summary>
    /// <returns>
    ///     The name.
    /// </returns>
    public override string ToString()
    {
        return Name;
    }

    /// <inheritdoc/>
    protected override Result<object?> GetMember(string name)
    {
        return _world.Members.TryGetValue(name, out object? member) && member is SampleObject obj
            ? Result.Ok<object?>(new MemberChain(obj.Path))
            : new MissingObjectError(Name, name);
    }
}

file sealed record MissingObjectError(
    string GroupName,
    string Name) : ResultError
{
    public override string Message => $"{GroupName} doesn't have an object {Name}.";
}
