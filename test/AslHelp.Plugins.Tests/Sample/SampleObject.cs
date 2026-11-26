using AslHelp.Engines;
using AslHelp.Engines.Errors;
using AslHelp.Memory;
using AslHelp.Memory.Watching;
using System;
using System.Collections;
using System.Collections.Generic;

namespace AslHelp.Plugins.Tests.Sample;

/// <summary>
///     Represents an object of a made-up engine that only exists in the tests, with a class name and members by name.
/// </summary>
/// <remarks>
///     The engine only uses public types of <c>AslHelp.Plugins</c> and <c>AslHelp.Engines</c>, so it shows that an engine plugin
///     outside the repo can build on them. A member is a number, a <see cref="string"/>, an <see cref="Address"/>,
///     another object, <see langword="null"/> for an object that isn't there, a <see cref="List{T}"/> of items,
///     a <see cref="Dictionary{TKey, TValue}"/> of items by key or a <see cref="StructValue"/>.
///     A member name matches ignoring case, but the exact name wins, like the names of a real engine.
/// </remarks>
/// <param name="name">The name of the object, which starts the text of its path.</param>
/// <param name="className">The name of the class of the object.</param>
internal sealed class SampleObject(
    string name,
    string className)
{
    /// <summary>
    ///     Gets the name of the class of the object.
    /// </summary>
    public string ClassName { get; } = className;

    /// <summary>
    ///     Gets the members of the object by name, which a test changes between ticks.
    /// </summary>
    public Dictionary<string, object?> Members { get; } = [];

    /// <summary>
    ///     Gets the name of the object.
    /// </summary>
    public string Name { get; } = name;

    /// <summary>
    ///     Gets the path that starts at the object.
    /// </summary>
    public IMemberPath Path => new SamplePath(this, [], true);

    /// <summary>
    ///     Creates a world of the made-up engine with a player and a boss that isn't there yet.
    /// </summary>
    /// <returns>
    ///     The world.
    /// </returns>
    public static SampleObject CreateWorld()
    {
        SampleObject player = new("Player", "Player");
        player.Members["Health"] = 100;
        player.Members["Position"] = new StructValue("Vector", ["X", "Y", "Z"], [1f, 2f, 3f]);
        player.Members["Items"] = new List<object?> { "sword", "shield" };
        player.Members["Stats"] = new Dictionary<string, object?> { ["two"] = 2 };

        SampleObject world = new("World", "World");
        world.Members["Player"] = player;
        world.Members["Boss"] = null;

        return world;
    }
}

file sealed class SamplePath(
    SampleObject root,
    SampleStep[] steps,
    bool isChecked) : IMemberPath
{
    public bool IsChecked => isChecked;

    public Result<IMemberPath> Count()
    {
        return Step(new CountStep());
    }

    public Watcher<object?> CreateWatcher(ITickCounter ticks)
    {
        return new SampleWatcher<object?>(ticks, this);
    }

    Watcher IWatcherSource.CreateWatcher(ITickCounter ticks)
    {
        return CreateWatcher(ticks);
    }

    public Result<IMemberPath> Item(PathKey key)
    {
        return Step(new ItemStep(key));
    }

    public Result<IMemberPath> Member(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        return Step(new MemberStep(name));
    }

    public Result<object?> Read()
    {
        return Read(out _);
    }

    public Result<T> Read<T>()
    {
        if (!Read(out _).TryUnwrap(out object? value, out var error))
        {
            return error;
        }

        return value is T typed ? typed : new WrongTypeError(this, typeof(T).Name);
    }

    public override string ToString()
    {
        return root.Name + string.Concat<SampleStep>(steps);
    }

    public Result<IWatcherSource<T>> Value<T>()
    {
        if (Read(out _).TryUnwrap(out object? value) && value is not T)
        {
            return new WrongTypeError(this, typeof(T).Name);
        }

        return Result.Ok<IWatcherSource<T>>(new SampleSource<T>(this));
    }

    // Read the value at the end. fits is false when the path doesn't fit the members it reads, so a step fails at once.
    private Result<object?> Read(out bool fits)
    {
        fits = true;
        object? current = root;

        for (int i = 0; i < steps.Length; i++)
        {
            switch (steps[i], current)
            {
                case (_, null):
                {
                    return new NullObjectError(this, Start(i));
                }
                case (MemberStep member, SampleObject obj):
                {
                    if (!TryGetMember(obj, member.Name, out current))
                    {
                        fits = false;

                        return new MissingMemberError(obj.ClassName, member.Name);
                    }

                    break;
                }
                case (MemberStep member, StructValue value):
                {
                    if (!value.TryGetValue(member.Name, out current))
                    {
                        fits = false;

                        return new MissingMemberError(value.TypeName, member.Name);
                    }

                    break;
                }
                case (ItemStep { Key.Value: long index }, List<object?> list):
                {
                    if (index >= list.Count)
                    {
                        return new MissingItemError(Start(i), steps[i]);
                    }

                    current = list[(int)index];
                    break;
                }
                case (ItemStep { Key.Value: string key }, Dictionary<string, object?> map):
                {
                    if (!map.TryGetValue(key, out current))
                    {
                        return new MissingItemError(Start(i), steps[i]);
                    }

                    break;
                }
                case (CountStep, ICollection collection):
                {
                    current = collection.Count;
                    break;
                }
                default:
                {
                    fits = false;

                    return new MismatchError(Start(i), steps[i]);
                }
            }
        }

        return Result.Ok(current);
    }

    private static bool TryGetMember(SampleObject obj, string name, out object? member)
    {
        if (obj.Members.TryGetValue(name, out member))
        {
            return true;
        }

        foreach (var pair in obj.Members)
        {
            if (string.Equals(pair.Key, name, StringComparison.OrdinalIgnoreCase))
            {
                member = pair.Value;
                return true;
            }
        }

        return false;
    }

    private SamplePath Start(int stepCount)
    {
        var start = new SampleStep[stepCount];
        Array.Copy(steps, start, stepCount);

        return new SamplePath(root, start, true);
    }

    // Check the step when the path reads to its end or doesn't fit. Any other failure leaves the step unchecked, like a null object.
    private Result<IMemberPath> Step(SampleStep step)
    {
        SamplePath reading = new(root, [.. steps, step], true);
        bool read = !reading.Read(out bool fits).TryUnwrapErr(out var error);

        return !fits ? error! : Result.Ok<IMemberPath>(new SamplePath(root, [.. steps, step], read));
    }
}

file sealed class SampleSource<T>(
    SamplePath path) : IWatcherSource<T>
{
    public Watcher<T> CreateWatcher(ITickCounter ticks)
    {
        return new SampleWatcher<T>(ticks, path);
    }

    Watcher IWatcherSource.CreateWatcher(ITickCounter ticks)
    {
        return CreateWatcher(ticks);
    }
}

file sealed class SampleWatcher<T>(
    ITickCounter ticks,
    SamplePath path) : Watcher<T>(ticks)
{
    public override string ToString()
    {
        return path.ToString();
    }

    protected override Result<T> Read()
    {
        return path.Read<T>();
    }
}

file abstract record SampleStep;

file sealed record CountStep : SampleStep
{
    public override string ToString()
    {
        return ".Count";
    }
}

file sealed record ItemStep(
    PathKey Key) : SampleStep
{
    public override string ToString()
    {
        return $"[{Key}]";
    }
}

file sealed record MemberStep(
    string Name) : SampleStep
{
    public override string ToString()
    {
        return "." + Name;
    }
}

file sealed record MismatchError(
    SamplePath Start,
    SampleStep Step) : MemberPathError
{
    public override bool IsShapeMismatch => true;

    public override string Message => $"{Start} doesn't take {Step}.";
}

file sealed record MissingItemError(
    SamplePath Start,
    SampleStep Step) : MemberPathError
{
    public override bool IsShapeMismatch => false;

    public override string Message => $"{Start} doesn't have the item {Step}.";
}

file sealed record MissingMemberError(
    string TypeName,
    string Name) : MemberPathError
{
    public override bool IsShapeMismatch => true;

    public override string Message => $"{TypeName} doesn't have a member {Name}.";
}

file sealed record NullObjectError(
    SamplePath Path,
    SamplePath Start) : MemberPathError
{
    public override bool IsShapeMismatch => false;

    public override string Message => $"Can't read {Path}: {Start} is null.";
}

file sealed record WrongTypeError(
    SamplePath Path,
    string TypeName) : MemberPathError
{
    public override bool IsShapeMismatch => true;

    public override string Message => $"{Path} isn't a {TypeName}.";
}
