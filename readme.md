# AslHelp.Plugins

This repo contains the plugins that a LiveSplit script loads to read a game's memory. They're built on [AslHelp.Memory](https://github.com/asl-help/AslHelp.Memory) and [AslHelp.Engines](https://github.com/asl-help/AslHelp.Engines).

## Script

Each plugin is 1 dll. Copy it into LiveSplit's `Components` folder without the `.dll` extension, like `Components/asl-help-unreal`. It has `Plugin` in it. A script uses it like this:

```cs
startup
{
    vars.AslHelp = Assembly.Load(File.ReadAllBytes("Components/asl-help-unreal")).CreateInstance("Plugin");
    vars.AslHelp.Initialize("game.jsonc");
    vars.AslHelp.Settings.Add(new Dictionary<string, string> { { "start", "Start on the 1st level" } });
    vars.AslHelp.AlertLoadless();
}

init
{
    vars.AslHelp.Watchers["hp"] = vars.AslHelp.Unreal.GWorld.AuthorityGameMode.Stats.Hp;
    vars.AslHelp.Watchers["lives"] = vars.AslHelp.Watch<int>(0x1234, 0x10);
}

update
{
    vars.AslHelp.Update();
    vars.AslHelp.Watchers.MapTo(current);
    vars.Log("hp: " + current.hp);
}

exit
{
    vars.AslHelp.Exit();
}

shutdown
{
    vars.AslHelp.Shutdown();
}
```

| Call | Where | What it does |
|---|---|---|
| `Initialize()`, `Initialize("game.jsonc")`, `Initialize(new { gameName = "Game" })` | `startup {}`, once | Sets up the plugin with the default options, an options file beside the script or an anonymous object with the keys of the file in any letter case. Throws in any other action. |
| `Watchers["hp"] = x` | `init {}` | Registers a LiveSplit watcher or the watcher of a chain under a name. |
| `Update()` | 1st line of `update {}` | Updates every watcher of `Watchers` and every file watcher, 1 read each. Chains with the same start read it once. It also logs why a watcher of the plugin failed to read. |
| `Watchers.MapTo(current)` | `update {}` | Writes the value of each watcher into `current`, so `current.hp` works. It doesn't read anything. |
| `Exit()` | `exit {}` | Closes the game's memory and removes the watchers. |
| `Shutdown()` | `shutdown {}` | Does the same as `Exit()` and stops every later game read. |
| `Game = null` | any action | Makes LiveSplit look for the process again and run `init {}` again, like for a launcher with the game's name. Return right after it. |

`vars.AslHelp.Watchers` keeps the watchers of the script by name. It takes a chain, a watcher of the plugin or a plain LiveSplit watcher. `vars.AslHelp.Watchers["hp"]` gives back a LiveSplit watcher, also for a chain, so every watcher works like in any script:

- `Current`, `Old`, `Changed`, `Enabled`, `UpdateInterval` and `Reset()`.
- `OnChanged` after a cast to `MemoryWatcher<int>` or `StringWatcher`.
- `FailAction`: `SetZeroOrNull` (default for a chain or a watcher of the plugin) sets 0 or `null` when a read fails, `DontUpdate` keeps the last value. A plain LiveSplit watcher keeps its own default, `DontUpdate`.
- `Current` is 0 or `null` until the 1st read that works.

`Watchers` also has `ResetAll()` like a LiveSplit list, `Count` and `foreach` in the order of the 1st set. Only `vars.AslHelp.Update()` updates them. When a watcher throws, the other watchers still update and `Update()` throws its error after them. Setting a name again replaces its watcher. The plugin also removes the watchers when the game process changes, so a script without `Exit()` still works.

The watchers of the plugin also work in a LiveSplit `MemoryWatcherList` of the script, next to the watchers of LiveSplit. `Watch(chain)` gives the watcher of a chain for such a list. Each `Update` of a plugin watcher is 1 read, so a script with its own list doesn't need `vars.AslHelp.Update()`:

```cs
init
{
    var hp = vars.AslHelp.Watch(vars.AslHelp.Unreal.GWorld.AuthorityGameMode.Stats.Hp);
    hp.Name = "hp";
    vars.Watchers = new MemoryWatcherList
    {
        hp,
        new MemoryWatcher<int>(new DeepPointer("game.dll", 0x1234, 0x10)) { Name = "lives" },
    };
}

update
{
    vars.Watchers.UpdateAll(game);
}

split
{
    return vars.Watchers["hp"].Changed && (int)vars.Watchers["hp"].Current == 0;
}
```

Chains in `vars.AslHelp.Watchers` read the start they share once per update. Chains in a list of the script read it once each. A watcher that `vars.AslHelp.Update()` updated ignores the next `UpdateAll(game)`, so a watcher in `Watchers` and in a list of the script doesn't read twice in 1 tick.

A load from bytes doesn't keep the file open, so a new build can replace it while LiveSplit runs. Each script gets its own copy of the plugin. Leave the extension off, because LiveSplit loads every `Components/*.dll` when it starts and keeps those files open until you close it.

To debug the plugin, copy its `.pdb` next to it and pass both files. An exception from the plugin then shows the file and line of the plugin's source.

```cs
vars.AslHelp = Assembly.Load(
    File.ReadAllBytes("Components/asl-help-unreal"),
    File.ReadAllBytes("Components/asl-help-unreal.pdb")).CreateInstance("Plugin");
```

## Plain

`asl-help-plain` is the plugin for a game without an engine plugin. It doesn't read any engine, so it doesn't have a surface like `Unreal`. Everything else on this page works the same: the watchers, `Memory`, the versions, the files, the options, the settings, the logs and the timer. Its options file points `"$schema"` at `schemas/plugin-options.schema.json`.

```cs
state("Game") { }

startup
{
    vars.AslHelp = Assembly.Load(File.ReadAllBytes("Components/asl-help-plain")).CreateInstance("Plugin");
    vars.AslHelp.Initialize();
}

init
{
    vars.AslHelp.Watchers["hp"] = vars.AslHelp.Watch<int>(0x1234, 0x10);
}

update
{
    vars.AslHelp.Update();
    vars.AslHelp.Watchers.MapTo(current);
}

shutdown
{
    vars.AslHelp.Shutdown();
}
```

## Unreal

`asl-help-unreal` reads games of Unreal Engine 3, 4 and 5. It reads the engine version from the game's executable and picks the profile document that fits from the documents it ships, so a script doesn't need any options for it.

```cs
state("Game-Win64-Shipping") { }

startup
{
    vars.AslHelp = Assembly.Load(File.ReadAllBytes("Components/asl-help-unreal")).CreateInstance("Plugin");
    vars.AslHelp.Initialize();
}

init
{
    var stats = vars.AslHelp.Unreal.GWorld.AuthorityGameMode.Stats;
    vars.AslHelp.Watchers["hp"] = stats.Hp;
    vars.AslHelp.Watchers["pos"] = stats.Spawn;
    vars.AslHelp.Watchers["second"] = stats.Scores[1];
    vars.AslHelp.Watchers["boss"] = stats.Bosses["final"];
    var item = vars.AslHelp.Unreal.GetPackage("/Script/Game").GetClass("Item").GetInstances()[0];
    vars.AslHelp.Watchers["item"] = item.ItemName;
    vars.Log("engine: " + vars.AslHelp.Unreal.EngineVersion);
}

update
{
    vars.AslHelp.Update();
    vars.AslHelp.Watchers.MapTo(current);
}

split
{
    return old.hp > 0 && current.hp == 0 || current.pos.X != old.pos.X;
}

exit
{
    vars.AslHelp.Exit();
}

shutdown
{
    vars.AslHelp.Shutdown();
}
```

`vars.AslHelp.Unreal` throws until the game is ready, so LiveSplit runs `init {}` again until it works. While the game is still starting, the plugin tries again on every init. After any other failed attach it tries again 64 inits later.

| What | How a script writes it |
|---|---|
| roots | `Unreal.GWorld`, `Unreal.GEngine`, `Unreal.GetSubsystem("MySubsystem")` (4.22 and later) |
| chain | `world.AuthorityGameMode.Stats.Hp`, `stats.Scores[1]`, `stats.Bosses["final"]`, `stats.Items.Count` |
| member that isn't a C# name | `stats["Is Dead?"]`, `stats.Spawn["Max HP"]`. After a map, text in brackets is a key, like `stats.Bosses["final"]`. |
| watcher | `Watchers["hp"] = stats.Hp`, then `current.hp`, `old.hp`, `Watchers["hp"].Changed`. `Watch(stats.Hp)` for a list of the script. |
| one-off read | `Read(stats.Hp)`, `Read<int>(stats.Hp)` |
| one-off read that may fail | `TryRead(out hp, stats.Hp)`, `TryRead<int>(out hp, stats.Hp)` return `false` instead of throwing |
| struct | `Watchers["pos"] = stats.Spawn`, then `current.pos.X`, `old.pos.X` |
| packages | `Unreal.GetPackages()`, `Unreal.GetPackage("/Script/Game")` (`"Game"` on Unreal Engine 3), each with `Name` and `Address` |
| classes | `package.GetClass("Item")`, `package.Item`, `package.GetClasses()`, each with `Name` and `Address` |
| members | `klass.GetProperty("Hp")`, `klass.GetProperties()`, each with `Name`, `ClassName` (like `IntProperty`), `Offset`, `ElementSize` and `Address` |
| live objects | `klass.GetInstances()[0].ItemName`, each instance starts a chain |
| subclasses | `klass.GetDerivedClasses()` |
| version and profile | `Unreal.EngineVersion` (like `4.19.2` or `3.7258` for a UDK build) and `Unreal.ProfileName` (the picked document) |

`vars.Log` writes a package and a class as their name. `vars.Log(klass.GetProperty("Hp"))` writes `IntProperty Hp @ 0x88 (4 bytes)` and `vars.Log(stats.Hp)` writes `GWorld.AuthorityGameMode.Stats.Hp`. A class written as a member of a package, like `package.Item`, only works for a name that isn't a member of the package itself (`Name`, `Address`, `GetClass`, `GetClasses`). Use `GetClass` for those.

A chain doesn't read on its own. Register it as a watcher and read `current` or read it once with `Read`. Package, class and member names are case-sensitive, so `stats.hp` doesn't find `Hp`. `Count` after an array, set or map reads the number of its items. After an object it reads the member `Count`.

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
| a set | `HashSet<T>`, `HashSet<IntPtr>` for objects and `HashSet<StructMembers>` for structs |
| a map | `Dictionary<TKey, TValue>`. A map with objects or structs as its keys or values is a `Dictionary<object, object>` with objects as `IntPtr` and structs by members. |
| any, before the 1st read that works | `null` |

A member in the middle can be an object or a struct, like `AuthorityGameMode` and `Stats` above.

A chain doesn't read the game while a script writes it, so a misspelled member shows up on the 1st read. Its watcher logs the class and the member once as an error and `Read` throws with them. When an object on the way is still null, the watcher logs the reason once, then `ok` when it reads.

| Option | What it does |
|---|---|
| `unreal.version` | Engine version of the game, like `4.27.2`, for an executable without an engine version stamp. A UDK version is 3 and the engine build, like `3.8225`. |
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
| `unreal profile warning: No profile lists unreal4 4.28.0 win-x64-shipping. Using 4.27.2, the nearest lower version.` | warning when no document lists the minor of the game and the plugin took the document of a lower minor |
| `unreal attach: ok` | the plugin found the engine in the game |
| `unreal attach: Can't find NameTable in Game.exe. ...` | the attach failed, once per reason |
| `watcher hp: Can't read GWorld.AuthorityGameMode.Stats.Hp: GWorld.AuthorityGameMode is null.` | a watcher of a chain can't read. The plugin checks the latest read on each update and logs each reason once. |
| `watcher hp: GameMode doesn't have a member Hpp.` | error when the 1st read shows a typo |
| `watcher hp: ok` | it reads again |

Use a `switch` on the version when another build of the game needs other chains:

```cs
init
{
    version = vars.AslHelp.Version;
    var mode = vars.AslHelp.Unreal.GWorld.AuthorityGameMode;
    switch (version)
    {
        case "1.0":
            vars.AslHelp.Watchers["hp"] = mode.Stats.Hp;
            break;
        default:
            vars.AslHelp.Watchers["hp"] = mode.PlayerStats.Health;
            break;
    }
}
```

## Pointer watchers

| Call | Watches |
|---|---|
| `Watch<int>(path)` | 1 value, like `int`, `float` or `bool`. It's a `MemoryWatcher<int>`. |
| `WatchArray<int>(4, path)` | 4 values in a row. `Changed` is true when any of them changed. |
| `WatchString(64, ReadStringType.UTF8, path)` | a string of up to 64 units. It's a `StringWatcher`. |

The path starts at an offset into the main module, an offset into a module or an address. Then it reads the pointer there and adds the next offset, once per offset, like a `DeepPointer` of LiveSplit.

| Start | Example |
|---|---|
| offset in the main module | `Watch<int>(0x1234, 0x10, 0x8)` |
| offset in a module | `Watch<int>("game.dll", 0x1234, 0x10)` or `Watch<int>(vars.AslHelp.Memory.Modules["game.dll"], 0x1234, 0x10)` |
| address | `Watch<int>(address, 0x10)`, with an `IntPtr` from `Memory` |

The length of a string is in bytes for `ASCII` and `UTF8` and in chars for `UTF16`. `AutoDetect` counts in the unit of the encoding it picks, so 64 reads 128 bytes when it picks UTF-16. `game.ReadString` of LiveSplit counts bytes, so its 64 for a UTF-16 string is 32 here. With `AutoDetect`, pass the most chars the string can have.

A watcher finds its module once, so a module that isn't loaded yet fails in the line that creates the watcher. A read that fails sets the value to 0 or `null`. Set `FailAction` to `DontUpdate` to keep the last value, like in LiveSplit. Give a pointer watcher in a list of the script a `Name`, so its log lines show which one failed.

## Memory

`vars.AslHelp.Memory` reads and writes the game right away. Its reads and writes take the same paths as the watchers and throw when they fail.

| Call | Returns |
|---|---|
| `Read<int>(path)`, `ReadArray<int>(4, path)` | the value or the values |
| `ReadString(64, ReadStringType.UTF8, path)` | the string, cut at the 1st 0 |
| `ReadPointer(path)` | the pointer at the end of the path |
| `Deref(path)` | the address at the end of the path |
| `MainModule`, `Modules["game.dll"]` | the module with `Name`, `Path`, `Base` and `Size`. A `foreach` over `Modules` lists every loaded module. `Modules.ContainsKey("game.dll")` is `false` for a module that isn't loaded. |
| `PointerSize` | the size of a pointer of the game in bytes, 4 or 8 |
| `Scan("48 8B 05 ?? ?? ?? ??", 3)` | the 1st match in the main module plus 3. `Scan("game.dll", signature, 3)` or `Scan(module, signature, 3)` searches a module and `Scan(address, size, signature, 3)` the bytes at an address. |
| `ScanGlobal("48 8B 05 ?? ?? ?? ??", 3)` | the global that the instruction at the 1st match points at, with the match plus 3 at its 4-byte operand. Same forms as `Scan`. |
| `ScanBranch("E8 ?? ?? ?? ??", 1)` | the target of the call or jump at the 1st match, with the same forms |
| `ScanAll(...)`, `ScanAllGlobal(...)`, `ScanAllBranch(...)` | the same for every match. Use them in a `foreach`: the memory is read while the loop runs, so a `break` stops the scan and a 2nd `foreach` scans again. For a count or an index, copy the matches with `new List<IntPtr>(vars.AslHelp.Memory.ScanAll(...))`. Empty when nothing matches. |
| `ReadGlobal(address)` | the global that an instruction like `48 8B 05` points at, with `address` at its 4-byte operand |
| `ReadBranch(address)` | the target of a call or jump like `E8`, with `address` at its operand |

The Global and Branch calls take the number of bytes of the instruction after its 4-byte operand as a last argument, like 1 for `cmp byte [rip + 0x100], 1` (`80 3D ?? ?? ?? ?? 01`). Leave the argument out when the operand ends the instruction. A Global or Branch scan skips a match whose operand doesn't read and goes on to the next match. On x86 the operand of a global is the address itself.

`Write(100, path)` and `WriteArray(new byte[] { 0x90, 0x90 }, path)` write a value or the values at the end of a path.

Each read, write, `Deref` and `Scan` has a Try form, like `TryRead<int>(out hp, path)`, `TryWrite(100, path)`, `TryScan(out found, signature)` or `TryScanGlobal(out world, signature, 3)`. It returns `false` instead of throwing when the game, the module, the path or the read fails. A wrong argument, like a negative length, still throws.

```cs
IntPtr world = vars.AslHelp.Memory.ScanGlobal("48 8B 05 ?? ?? ?? ?? 48 85 C0", 3);
vars.AslHelp.Watchers["level"] = vars.AslHelp.WatchString(64, ReadStringType.UTF16, world, 0x30, 0x0);
```

## Versions

The `versions` option lists the versions of the game in order. A version has a `version` name and sets a `hash`, a `memorySize` or both. A version that sets both only matches when both match. The plugin checks them against the main module unless the version sets a `module`. 2 entries can have the same name, like the Steam and the GOG build of 1.0.

```jsonc
{
    "versions": [
        { "version": "1.0", "hash": "<SHA256 of the Steam game.exe>" },
        { "version": "1.0", "hash": "<SHA256 of the GOG game.exe>" },
        { "version": "1.1", "memorySize": "0x1A2B000" },
        { "version": "1.1 DLC", "memorySize": 4096000, "module": "dlc.dll" },
    ],
}
```

`vars.AslHelp.Version` is the 1st version that matches or `""` when none does. The plugin logs it once per game process. When none matches, it also logs the hash and the memory size of the main module to copy into the option. `GetHash()` and `GetMemorySize()` return the hash and the memory size of the main module. `GetHash("dlc.dll")` and `GetMemorySize("dlc.dll")` do the same for another module.

A plain `switch` sets up the watchers of each version:

```cs
init
{
    version = vars.AslHelp.Version;
    switch (version)
    {
        case "1.0":
            vars.AslHelp.Watchers["hp"] = vars.AslHelp.Watch<int>(0x1234, 0x10);
            break;
        case "1.1":
            vars.AslHelp.Watchers["hp"] = vars.AslHelp.Watch<int>(0x1250, 0x10);
            break;
    }
}
```

## Files

`vars.AslHelp.WatchFile("game.log")` watches a text file that the game appends lines to. A relative path starts in the folder of the script. The watcher starts at the end of the file and `vars.AslHelp.Update()` reads the new lines. It's a LiveSplit watcher too, so `UpdateAll(game)` of a list of the script reads them as well.

| Member | What it is |
|---|---|
| `Lines` | the lines the file got on the latest update |
| `Current`, `Old` | the last line and the last line of the update before |
| `Changed` | true when a line arrived |
| `Contains("loaded")` | true when a line of the latest update contains the text |
| `Path` | the full path of the file |

A file that got shorter gets read from the top again, like the new log of a game that started again. The same file returns the same watcher.

## Options

`game.jsonc` is JSON with comments and trailing commas. An unknown key fails `Initialize`. A key like `"unreal:version": "4.27"` sets 1 option inside `unreal` without writing out the object. The same file can't also write out that object. Point `"$schema"` at `schemas/plugin-options.schema.json` to get completion in an editor. An engine plugin adds its own keys, so an Unreal script points at `schemas/unreal-plugin-options.schema.json`.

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
| `logLevel` | `information` | Lowest level that reaches the LiveSplit log: `trace`, `debug`, `information`, `warning`, `error`, `off`. |
| `logFiles` | none | Log files with `path`, `logLevel`, `maxLines` (4096) and `linesToErase` (512). `linesToErase` has to be at least a sixteenth of `maxLines`. |
| `settings` | none | Settings by id with `label`, `enabled`, `toolTip` and `children`. |
| `versions` | none | Game versions in order with `version`, `hash`, `memorySize` and `module`. See [Versions](#versions). |

## Settings

`Settings.Add` only works in `startup {}`. The script reads a setting with `settings["boss"]` as usual.

- `Settings.Add(new Dictionary<string, string> { { "boss", "Boss" } })`: id and label. Every setting is enabled and at the top level.
- `Settings.Add(new object[,] { { "boss", false, "Boss", "splits", "Split on the boss." } })`: a row has (id), (id, label), (id, enabled, parent), (id, enabled, label, parent) or (id, enabled, label, parent, toolTip).

A parent comes before its children and an id can only be added once. A parent can also be a setting the script added with `settings.Add`.

## Logging

| Call | What it does |
|---|---|
| `vars.Log(value)` | Writes `[Game] value` to the LiveSplit log, the same place `print` writes to. `Initialize` sets it. The text is `value.ToString()` and `null` is an empty line. |
| `vars.LogFormat("hp: {0}", hp)` | Same with a format string. It writes a number like `1.5` on every Windows language. |
| `LogToFile(path, logLevel, maxLines, linesToErase)` | Adds a log file in the folder of the script. Every argument is optional. The file erases its oldest lines when it grows past `maxLines`. |

`vars.AslHelp.Log` and `vars.AslHelp.LogFormat` work too. The plugin writes its own lines under `[asl-help]`, like `[asl-help] version: 1.0`. The lines of AslHelp.Memory go there too, like a failed read at the `trace` level. Warnings and errors have their level in front, like `[warn] [asl-help]`. Every line has it when `logLevel` is `debug` or `trace`. The `trace` level also ends a line of the script with its action and its line in the script, like `[info] [Game] hp: 5 (update @ Game.asl:42)`. An error in a script action shows the frames of the code that threw instead of the frames of LiveSplit. The log files of the script get the error too. A script with log files needs `Shutdown()` in `shutdown {}`. Without it the files stay open until LiveSplit closes.

## Timer

| Call | What it does |
|---|---|
| `Timer.Phase` | `NotRunning`, `Running`, `Paused` or `Ended`. |
| `Timer.Start()`, `Split()`, `Skip()`, `Undo()`, `Reset()` | Same as the buttons of LiveSplit. |
| `Timer.Pause()`, `Resume()` | Pause only pauses a running timer and resume only resumes a paused one. |
| `Timer.UndoAllPauses()`, `InitializeGameTime()` | Same as in LiveSplit. |
| `AlertGameTime()`, `AlertLoadless()`, `AlertRealTime()` | Offers to switch the timing method once per script load, with a yes/no window. Skipped when the timer already uses it. Takes an optional message. |

## Libraries

`AslHelp.Plugins` is the base every plugin builds on. An engine plugin derives from `PluginBase` and attaches its own surface through `IEngine<TSurface>` and `AttachedEngine<TSurface>`. It adds its own options with `AddOptions<TOptions>()` in its constructor and reads them from the returned part after `Initialize`. The surface attaches on the 1st use per game process and throws until the attach works, so `init {}` runs again until the game is ready.

`AslHelp.Plugins.Members` lets a script write the paths of an engine library as code. `new MemberChain(path)` takes any `IMemberPath` of [AslHelp.Engines](https://github.com/asl-help/AslHelp.Engines) and gives `root.A.B`, `[2]`, `["key"]` and `.Count`. A script assigns a chain to `Watchers["name"]` or passes it to `Watch` or `Read`. `DynamicMembers` is the base for any other value whose members a script writes by name, like a package whose classes are its members. `StructMembers` gives the members of a `StructValue` by name. A struct value or an `Address` that reaches a script through `current` or a member of `DynamicMembers` turns into `StructMembers` or an `IntPtr`, also inside an array, a set or a map. A surface gives an `Address` to a script as `(IntPtr)address`. An engine plugin writes a warning under `[asl-help]` with the protected `Log(LogLevel, value)`.

The plugins compile against the master branch of LiveSplit in the submodule `lib/LiveSplit`. After a clone, run `git submodule update --init lib/LiveSplit` and `git -C lib/LiveSplit submodule update --init lib/SpeedrunComSharp components/LiveSplit.ScriptableAutoSplit` before the 1st build. The base doesn't pass its LiveSplit references on, so an engine plugin that calls the watcher or read methods of the base needs its own reference to `LiveSplit.Core` for `ReadStringType` and the watcher types.
