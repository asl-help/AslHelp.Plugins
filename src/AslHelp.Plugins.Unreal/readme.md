# AslHelp.Plugins.Unreal

`asl-help-unreal` reads Unreal Engine 3, 4 and 5 games through their own classes and members. The [main readme](../../readme.md) covers the install, the full script and everything that isn't about Unreal.

## Use

Use the name of the process that runs the game in `state(...)`. That's often `Game-Win64-Shipping`, because `Game.exe` only starts it. Load `Components/asl-help-unreal` in `startup {}` and add the watchers in `init {}`:

```cs
var stats = vars.AslHelp.Unreal.GWorld.AuthorityGameMode.Stats;
vars.AslHelp.Watchers["hp"] = stats.Hp;
vars.AslHelp.Watchers["pos"] = stats.Spawn;
```

```text
[asl-help] unreal version: 4.19.2
[asl-help] unreal platform: win-x64-shipping
[asl-help] unreal profile: Profiles/unreal4-4.18.3-win-x64-shipping.json
[asl-help] unreal attach: ok
```

`vars.AslHelp.Unreal` throws while the game is still starting. LiveSplit then runs `init {}` again until it works.

## Roots

| `vars.AslHelp.Unreal` | What it is |
|---|---|
| `GWorld` | the current world |
| `GEngine` | the engine object |
| `GetSubsystem("MySubsystem")` | a subsystem of the game instance, from 4.22 on |
| `EngineVersion` | the version, like `4.19.2`, or `3.7258` for a UDK build |

`GWorld` doesn't have members on Unreal Engine 3. Start at `GEngine` or an [instance](#packages-and-classes) there.

## Chains

| Chain | What it reads |
|---|---|
| `stats.Hp` | a member of an object or struct |
| `stats.Scores[1]` | an item of an array |
| `stats.Bosses["final"]` | the value for a key of a map |
| `stats.Scores.Count` | the number of items in an array, set or map |
| `stats["Is Dead?"]` | a member whose name isn't valid in C# |

A chain doesn't read the game on its own. Set it as a watcher or read it once with `vars.AslHelp.Read<int>(stats.Hp)`. `TryRead<int>(out hp, stats.Hp)` returns `false` instead of throwing. `Watch(stats.Hp)` returns a watcher for your own `MemoryWatcherList`.

Chains are case-sensitive, so `stats.hp` doesn't find `Hp`. A typo in a chain only shows up in the log after the 1st read.

## Packages and classes

```cs
var item = vars.AslHelp.Unreal.GetPackage("/Script/Game").GetClass("Item");
vars.AslHelp.Watchers["item"] = item.GetInstances()[0].ItemName;
vars.Log(item.GetProperty("Hp"));
```

```text
[Game] IntProperty Hp @ 0x88 (4 bytes)
```

| Type | Members |
|---|---|
| `Unreal` | `GetPackage(name)`, `GetPackages()` |
| package | `Name`, `Address`, `GetClass(name)`, `GetClasses()` |
| class | `Name`, `Address`, `GetInstances()`, `GetDerivedClasses()`, `GetProperty(name)`, `GetProperties()` |
| property | `Name`, `Address`, `ClassName`, `Offset`, `ElementSize` |

- Unreal Engine 3 packages don't have the `/Script/` part, like `GetPackage("Game")`.
- Leave out the C++ prefix of a class, like `Actor` for `AActor`.
- `package.Item` is short for `package.GetClass("Item")`.
- `GetInstances()` leaves out derived classes. Each instance starts a chain.
- `GetProperty` also searches the base classes, but `GetProperties()` doesn't.

## Value types

| Property | Value in `current` |
|---|---|
| number, `BoolProperty` | `int`, `float`, `bool` and so on |
| `EnumProperty` | the number |
| `NameProperty`, `StrProperty` | `string` |
| object | its address as an `IntPtr`, `IntPtr.Zero` for no object |
| struct | its members, like `current.pos.X` |
| array, set | `T[]`, `HashSet<T>` |
| map | `Dictionary<TKey, TValue>` |

A map with objects or structs is a `Dictionary<object, object>`. Any value is `null` until the 1st read that works.

## Unreal options

Most games don't need any of these.

```jsonc
{
    "$schema": "https://raw.githubusercontent.com/asl-help/AslHelp.Plugins/main/schemas/unreal-plugin-options.schema.json",
    "unreal": { "version": "4.27.2" },
}
```

| Option | Default | What it does |
|---|---|---|
| `unreal.configuration` | from the name of the exe | `shipping` or `development` |
| `unreal.profiles` | none | profile documents that win over the shipped ones |
| `unreal.version` | from the exe | engine version, like `4.27.2`, or `3.8225` for a UDK build |

Set `unreal.version` when the attach fails because the exe doesn't have an engine version stamp.

## Unreal log lines

| Line | What it means |
|---|---|
| `unreal profile warning: No profile lists ...` | The plugin uses the profile of a lower version. Check your values. |
| `unreal attach: <reason>` | The plugin didn't find the engine in the game. |
| `watcher hp: ... GWorld.AuthorityGameMode is null.` | An object on the way doesn't exist yet. |
| `watcher hp: ... Class Stats doesn't have a property Hpp.` | A name in the chain is wrong. |
