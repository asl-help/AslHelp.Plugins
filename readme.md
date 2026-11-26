# AslHelp.Plugins

This repo contains the plugins that a LiveSplit script loads to read a game's memory. They're built on [AslHelp.Memory](https://github.com/asl-help/AslHelp.Memory) and [AslHelp.Engines](https://github.com/asl-help/AslHelp.Engines).

## Script

Each engine plugin is 1 dll. Copy it into LiveSplit's `Components` folder without the `.dll` extension, like `Components/asl-help-unreal`. It has a `Plugin` type in it. A script uses it like this:

```cs
startup
{
    vars.Helper = Assembly.Load(File.ReadAllBytes("Components/asl-help-unreal")).CreateInstance("Plugin");
    vars.Helper.Initialize("game.jsonc");
    vars.Helper.Settings.Add(new Dictionary<string, string> { { "start", "Start on the 1st level" } });
    vars.Helper.AlertLoadless();
}

init
{
    vars.Helper.Watchers["hp"] = vars.Helper.Unreal.GetGWorld().AuthorityGameMode.Stats.Hp;
    vars.Helper.Watchers["lives"] = vars.Helper.Watch<int>(0x1234, 0x10);
    vars.Helper.Load();
}

update
{
    vars.Helper.Update();
    vars.Helper.Watchers.MapTo(current);
    vars.Log("hp: " + current.hp);
}

exit
{
    vars.Helper.Exit();
}

shutdown
{
    vars.Helper.Shutdown();
}
```

| Call | Where | What it does |
|---|---|---|
| `Initialize()`, `Initialize("game.jsonc")`, `Initialize(new { gameName = "Game" })` | `startup {}`, once | Sets up the plugin with the default options, an options file beside the script or an anonymous object with the keys of the file. Throws in any other action. |
| `Watchers["hp"] = x` | `init {}` | Registers a watcher or the watcher of a chain under a name. |
| `Load()` | last line of `init {}` | Finishes the setup of the watchers. |
| `Update()` | 1st line of `update {}` | Starts the next tick. A watcher reads at most once per tick and only when the script or `MapTo` uses it. It also logs why the latest read of a watcher of a chain failed. |
| `Watchers.MapTo(current)` | `update {}` | Writes the value of each watcher into `current`, so `current.hp` works. |
| `Exit()` | `exit {}` | Closes the game's memory and removes the watchers. |
| `Shutdown()` | `shutdown {}` | Does the same as `Exit()` and stops every later game read. |
| `Game = null` | any action | Makes LiveSplit look for the process again and run `init {}` again, like for a launcher with the game's name. Return right after it. |

`vars.Helper.Watchers["hp"]` returns the watcher. It has `Current`, `Old`, `Changed`, `ChangedTo(value)`, `ChangedFrom(value)`, `Check(compare)`, `Enabled` and `FailAction`.

The plugin also removes the watchers when the game process changes, so a script without `Exit()` still works.

A load from bytes doesn't keep the file open, so a new build can replace it while LiveSplit runs. Each script gets its own copy of the plugin. Leave the extension off, because LiveSplit loads every `Components/*.dll` when it starts and keeps those files open until you close it.

To debug the plugin, copy its `.pdb` next to it and pass both files. An exception from the plugin then shows the file and line of the plugin's source.

```cs
vars.Helper = Assembly.Load(
    File.ReadAllBytes("Components/asl-help-unreal"),
    File.ReadAllBytes("Components/asl-help-unreal.pdb")).CreateInstance("Plugin");
```

## Unreal

`asl-help-unreal` reads games of Unreal Engine 3, 4 and 5. It reads the engine version from the game's executable and picks the profile document that fits from the documents it ships, so a script doesn't need any options for it.

```cs
state("Game-Win64-Shipping") { }

startup
{
    vars.Helper = Assembly.Load(File.ReadAllBytes("Components/asl-help-unreal")).CreateInstance("Plugin");
    vars.Helper.Initialize();
}

init
{
    var stats = vars.Helper.Unreal.GetGWorld().AuthorityGameMode.Stats;
    vars.Helper.Watchers["hp"] = stats.Hp;
    vars.Helper.Watchers["pos"] = stats.Spawn;
    vars.Helper.Watchers["second"] = stats.Scores[1];
    vars.Helper.Watchers["boss"] = stats.Bosses["final"];
    var item = vars.Helper.Unreal.GetPackage("/Script/Game").GetClass("Item").GetInstances()[0];
    vars.Helper.Watchers["item"] = item.ItemName;
    vars.Log("engine: " + vars.Helper.Unreal.EngineVersion);
    vars.Helper.Load();
}

update
{
    vars.Helper.Update();
    vars.Helper.Watchers.MapTo(current);
}

split
{
    return old.hp > 0 && current.hp == 0 || current.pos.X != old.pos.X;
}

exit
{
    vars.Helper.Exit();
}

shutdown
{
    vars.Helper.Shutdown();
}
```

`vars.Helper.Unreal` throws until the game is ready, so LiveSplit runs `init {}` again until it works. After a failed attach the plugin tries again 64 inits later.

| What | How a script writes it |
|---|---|
| roots | `Unreal.GetGWorld()`, `Unreal.GetGEngine()`, `Unreal.GetSubsystem("MySubsystem")` (4.22 and later) |
| chain | `world.AuthorityGameMode.Stats.Hp`, `stats.Scores[1]`, `stats.Bosses["final"]`, `stats.Items.Count` |
| watcher | `Watchers["hp"] = stats.Hp`, then `current.hp`, `old.hp`, `Watchers["hp"].Changed` |
| struct | `Watchers["pos"] = stats.Spawn`, then `current.pos.X`, `old.pos.X` |
| packages | `Unreal.GetPackages()`, `Unreal.GetPackage("/Script/Game")` (`"Game"` on Unreal Engine 3) |
| classes | `package.GetClass("Item")`, `package.Item`, `package.GetClasses()` |
| members | `klass.GetProperty("Hp")`, `klass.GetProperties()` |
| live objects | `klass.GetInstances()[0].ItemName`, each instance starts a chain |
| subclasses | `klass.GetDerivedClasses()` |
| version and profile | `Unreal.EngineVersion` (like `4.19.2`) and `Unreal.ProfileName` (the picked document) |

`vars.Log` writes a package and a class as their name. `vars.Log(klass.GetProperty("Hp"))` writes `IntProperty Hp @ 0x88 (4 bytes)` and `vars.Log(stats.Hp)` writes `GWorld.AuthorityGameMode.Stats.Hp`. A class written as a member of a package, like `package.Item`, only works for a name that isn't a member of the package itself (`Name`, `Address`, `GetClass`, `GetClasses`). Use `GetClass` for those.

A chain doesn't read on its own. Register it as a watcher and read `current`. `Count` reads the member `Count` of an object or else the number of items of an array, set or map.

| Value at the end | `current.x` |
|---|---|
| `IntProperty`, `FloatProperty` and the other numbers | `int`, `float` and so on |
| `BoolProperty` | `bool` |
| `ByteProperty` | `byte` |
| `EnumProperty` | the number type of the enum |
| `NameProperty`, `StrProperty` | `string` |
| an object or a weak object | its address as an `IntPtr`, `IntPtr.Zero` for none |
| a struct | its members by name, like `current.pos.X`. `vars.Log(current.pos)` writes `Vector(X: 1, Y: 2, Z: 3)`. |
| an array | a .NET array, like `int[]`, `IntPtr[]` for objects and `float[][]` for structs of numbers |
| a set or a map | `HashSet<T>` or `Dictionary<TKey, TValue>`, with objects as `IntPtr` and structs by members |
| any, before the 1st read that works | `null` |

A member in the middle can be an object or a struct, like `AuthorityGameMode` and `Stats` above.

A misspelled member throws at its line in `init {}` with the class and the member, once the objects on the way are there. When an object on the way is still null, the chain works and its watcher logs the reason once, then `ok` when it reads.

| Option | What it does |
|---|---|
| `unreal.version` | Engine version of the game, like `4.27.2`, for an executable without an engine version stamp. |
| `unreal.configuration` | `shipping` or `development`. The default reads it from the name of the executable, which is a guess for a development build. |
| `unreal.profiles` | Paths of more profile documents, relative to the script. `just measure` in [AslHelp.Engines](https://github.com/asl-help/AslHelp.Engines) writes them. They win over the shipped documents for the versions they list. |

```jsonc
{
    "gameName": "Game",
    "unreal": { "version": "4.27.2", "profiles": [ "game-profile.json" ] },
}
```

| Log line | When |
|---|---|
| `unreal version: 4.19.2` | the version the plugin read or got from `unreal.version`, once per game process |
| `unreal platform: win-x64-shipping` | the platform key of the documents |
| `unreal profile: Profiles/unreal4-4.18.3-win-x64-shipping.json` | the picked document, the full path for a file of `unreal.profiles` |
| `unreal profile warning: No profile lists unreal4 4.19.9 win-x64-shipping. Using 4.19.2 of the same minor.` | warning when no document lists the version and the plugin guessed |
| `unreal attach: ok` | the plugin found the engine in the game |
| `unreal attach: The 4.19.2 profile doesn't fit the game (...). ...` | the attach failed, once per reason |
| `watcher hp: Can't read GWorld.AuthorityGameMode.Stats.Hp: GWorld.AuthorityGameMode is null.` | a watcher of a chain can't read. The plugin checks the latest read on each update and logs each reason once. |
| `watcher hp: ok` | it reads again |

Use a `switch` on the version when another build of the game needs other chains:

```cs
init
{
    version = vars.Helper.Version;
    var mode = vars.Helper.Unreal.GetGWorld().AuthorityGameMode;
    switch (version)
    {
        case "1.0":
            vars.Helper.Watchers["hp"] = mode.Stats.Hp;
            break;
        default:
            vars.Helper.Watchers["hp"] = mode.PlayerStats.Health;
            break;
    }

    vars.Helper.Load();
}
```

## Pointer watchers

| Call | Watches |
|---|---|
| `Watch<int>(...)` | 1 value, like `int`, `float` or `bool` |
| `WatchArray<int>(4, ...)` | 4 values in a row. `Changed` is true when any of them changed. |
| `WatchString(64, ...)` | a UTF-8 string of up to 64 bytes |
| `WatchStringUtf16(64, ...)` | a UTF-16 string of up to 64 chars |

The `...` is where the pointer path starts, then its offsets. Each offset reads a pointer and adds the offset.

| Start | Example |
|---|---|
| offset in the main module | `Watch<int>(0x1234, 0x10, 0x8)` |
| offset in a module | `Watch<int>("game.dll", 0x1234, 0x10)` |
| address | `Watch<int>(address, 0x10)`, with an `IntPtr` from `Memory` |

A number is always an offset in the main module, so pass an absolute address as an `IntPtr`. A read that fails clears the value, like any watcher of AslHelp.Memory. Set `FailAction` to change that.

## Memory

`vars.Helper.Memory` reads the game right away. Its reads take the same starts as the watchers and throw when they fail.

| Call | Returns |
|---|---|
| `Read<int>(...)`, `ReadArray<int>(4, ...)` | the value or the values |
| `ReadString(64, ...)`, `ReadStringUtf16(64, ...)` | the string, cut at the 1st 0 |
| `ReadPointer(...)` | the pointer at the end of the path |
| `Deref(...)` | the address at the end of the path, without a read there |
| `MainModule`, `GetModule("game.dll")` | the module with `Name`, `Path`, `Base` and `Size` |
| `Scan("48 8B 05 ?? ?? ?? ??", 3)` | the 1st match in the main module plus 3. `Scan("game.dll", signature, 3)` searches a module and `Scan(address, size, signature, 3)` the bytes at an address. |
| `ScanAll(...)` | every match, with the same forms. Empty when nothing matches. |
| `ReadGlobal(address)` | the global that an instruction like `48 8B 05` points at, with `address` at its 4-byte operand. Pass the bytes from the operand to the end of the instruction as a 2nd argument when it's not 4. |
| `ReadBranch(address)` | the target of a call or jump like `E8`, with `address` at its operand |

```cs
IntPtr operand = vars.Helper.Memory.Scan("48 8B 05 ?? ?? ?? ?? 48 85 C0", 3);
IntPtr world = vars.Helper.Memory.ReadGlobal(operand);
vars.Helper.Watchers["level"] = vars.Helper.WatchStringUtf16(64, world, 0x30, 0x0);
```

## Versions

The `versions` option lists the versions of the game. A version sets a `hash`, a `memorySize` or both. A version that sets both only matches when both match. The plugin checks them against the main module unless the version sets a `module`.

```jsonc
{
    "versions": {
        "1.0": { "hash": "<SHA256 of game.exe>" },
        "1.1": { "memorySize": "0x1A2B000" },
        "1.1 DLC": { "memorySize": 4096000, "module": "dlc.dll" },
    },
}
```

`vars.Helper.Version` is the 1st version that matches or `""` when none does. The plugin logs it once per game process. When none matches, it also logs the hash and the memory size of the main module to copy into the option. `GetHash()` and `GetMemorySize()` return the hash and the memory size of the main module. `GetHash("dlc.dll")` returns the hash of another module.

A plain `switch` sets up the watchers of each version:

```cs
init
{
    version = vars.Helper.Version;
    switch (version)
    {
        case "1.0":
            vars.Helper.Watchers["hp"] = vars.Helper.Watch<int>(0x1234, 0x10);
            break;
        case "1.1":
            vars.Helper.Watchers["hp"] = vars.Helper.Watch<int>(0x1250, 0x10);
            break;
    }

    vars.Helper.Load();
}
```

## Files

`vars.Helper.WatchFile("game.log")` watches a text file that the game appends lines to. A relative path starts in the folder of the script. The watcher starts at the end of the file and reads it once per tick.

| Member | What it is |
|---|---|
| `Lines` | the lines the file got since the last tick |
| `Last` | the last line since the watcher started |
| `Contains("loaded")` | true when a line of this tick contains the text |

A file that got shorter gets read from the top again. Every file gets read from the top again when the game process changes. The same file returns the same watcher.

## Options

`game.jsonc` is JSON with comments and trailing commas. An unknown key fails `Initialize`. Point `"$schema"` at `schemas/plugin-options.schema.json` to get completion in an editor. An engine plugin adds its own keys, so an Unreal script points at `schemas/unreal-plugin-options.schema.json`.

```jsonc
{
    "gameName": "Game",
    "logLevel": "debug",
    "logFiles": [ { "path": "game.log", "maxLines": 4096 } ],
    "settings": {
        "splits": { "label": "Splits", "children": { "boss": { "enabled": false, "toolTip": "Split on the boss." } } },
    },
}
```

| Key | Default | What it does |
|---|---|---|
| `gameName` | name of the script file | Name in the log lines and the default log file name. |
| `logLevel` | `information` | Lowest level that reaches the LiveSplit log: `trace`, `debug`, `information`, `warning`, `error`, `off` (or `trce`, `dbug`, `info`, `warn`, `fail`). |
| `logFiles` | none | Log files with `path`, `logLevel`, `maxLines` (4096) and `linesToErase` (512). |
| `settings` | none | Settings by id with `label`, `enabled`, `toolTip` and `children`. |
| `versions` | none | Game versions by name with `hash`, `memorySize` and `module`. See [Versions](#versions). |

## Settings

`Settings.Add` only works in `startup {}`. The script reads a setting with `settings["boss"]` as usual.

- `Settings.Add(new Dictionary<string, string> { { "boss", "Boss" } })`: id and label. Every setting is enabled and at the top level.
- `Settings.Add(new object[,] { { "boss", "Boss", "splits", false, "Split on the boss." } })`: columns id, label, parent, enabled, toolTip. A table can stop after any column.

A parent comes before its children and an id can only be added once. A parent can also be a setting the script added with `settings.Add`.

## Logging

| Call | What it does |
|---|---|
| `vars.Log(value)` | Writes `[info] [Game] value` to the LiveSplit log, the same place `print` writes to. `Initialize` sets it. |
| `vars.LogFormat("hp: {0}", hp)` | Same with a format string. |
| `LogToFile(path, logLevel, maxLines, linesToErase)` | Adds a log file in the folder of the script. Every argument is optional. The file erases its oldest lines when it grows past `maxLines`. |

`vars.Helper.Log` and `vars.Helper.LogFormat` work too. A script with log files needs `Shutdown()` in `shutdown {}`. Without it the files stay open until LiveSplit closes.

## Timer

| Call | What it does |
|---|---|
| `Timer.Phase` | `NotRunning`, `Running`, `Paused` or `Ended`. |
| `Timer.Start()`, `Split()`, `Skip()`, `Undo()`, `Reset()` | Same as the buttons of LiveSplit. |
| `Timer.Pause()`, `Resume()` | Pause only pauses a running timer and resume only resumes a paused one. |
| `Timer.UndoAllPauses()`, `InitializeGameTime()` | Same as in LiveSplit. |
| `AlertGameTime()`, `AlertLoadless()`, `AlertRealTime()` | Offers to switch the timing method once per script load, with a yes/no window. Skipped when the timer already uses it. Takes an optional message. |

## Libraries

`AslHelp.Plugins` is the base the engine plugins build on. An engine plugin derives from `PluginBase` and attaches its own surface through `IEngine<TSurface>` and `AttachedEngine<TSurface>`. It adds its own options with `AddOptions<TOptions>()` in its constructor and reads them from the returned part after `Initialize`. The surface attaches on the 1st use per game process and throws until the attach works, so `init {}` runs again until the game is ready.

`AslHelp.Plugins.Members` lets a script write the paths of an engine library as code. `new MemberChain(path)` takes any `IMemberPath` of [AslHelp.Engines](https://github.com/asl-help/AslHelp.Engines) and gives `root.A.B`, `[2]`, `["key"]` and `.Count`. A script assigns a chain to `Watchers["name"]`. `DynamicMembers` is the base for any other value whose members a script writes by name, like a package whose classes are its members. `StructMembers` gives the members of a `StructValue` by name. A struct value or an `Address` that reaches a script through `current` or a member of `DynamicMembers` turns into `StructMembers` or an `IntPtr`, also inside an array, a set or a map. `PluginMemory.ToIntPtr` converts an `Address` for a property of a surface. An engine plugin writes a warning with the protected `Log(LogLevel, value)`.
