# AslHelp.Plugins

Plugins for LiveSplit that read and write a game's memory from an auto splitter script.

| Plugin | Games |
|---|---|
| `asl-help-plain` | any game, with pointer paths and signature scans |
| `asl-help-unreal` | Unreal Engine 3, 4 and 5, by [class and member](src/AslHelp.Plugins.Unreal/readme.md) |

Everything on this page except the [Unreal chains](#unreal-chains) works in both plugins.

## Install

Download the plugin from the [releases](https://github.com/asl-help/AslHelp.Plugins/releases) and copy it into LiveSplit's `Components` folder. Leave it without a `.dll` extension, because LiveSplit locks every `.dll` in that folder until you close it.

## Use

```cs
state("Game") { }

startup
{
    vars.AslHelp = Assembly.Load(File.ReadAllBytes("Components/asl-help-plain")).CreateInstance("Plugin");
    vars.AslHelp.Initialize();
}

init
{
    vars.AslHelp.Watchers["level"] = vars.AslHelp.Watch<int>(0x1234, 0x10);
}

update
{
    vars.AslHelp.Update();
    vars.AslHelp.Watchers.MapTo(current);

    if (vars.AslHelp.Watchers["level"].Changed)
    {
        vars.Log("level: " + current.level);
    }
}

split
{
    return current.level > old.level;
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

```text
[Game] level: 2
```

| `vars.AslHelp` | What it does |
|---|---|
| `Initialize()` | sets up the plugin and `vars.Log` |
| `Watchers["level"] = watcher` | adds or replaces a watcher |
| `Update()` | reads every watcher and watched file |
| `Watchers.MapTo(current)` | copies the values into `current` |
| `Exit()` | closes the game's memory and removes the watchers |
| `Shutdown()` | does the same and closes the log files |
| `Game = null` | makes LiveSplit look for the game again, like after a launcher with the same name |

`Initialize` only works in `startup {}`. A script with log files needs `Shutdown()`, or the files stay open until you close LiveSplit. Return from `init {}` right after `Game = null`, because the other calls throw until LiveSplit finds the game.

## Watchers

| Watcher | Value |
|---|---|
| `Watch<float>(0x1234, 0x10)` | a number, a `bool` or another struct |
| `WatchArray<byte>(4, 0x1234, 0x18)` | 4 values in a row |
| `WatchString(64, ReadStringType.UTF8, 0x1234, 0x20, 0x0)` | text up to the 1st 0 |
| `GetFunction(0x1234).Calls` | number of calls of a function |

The length of a string counts bytes for `ASCII` and `UTF8` but chars for `UTF16`. LiveSplit always counts bytes, so its 64 for a UTF-16 string is 32 here. `AutoDetect` counts in the unit of the encoding it finds.

These are LiveSplit watchers with `Current`, `Old` and `Changed`. A failed read sets the value to 0 or `null`, unless you set `FailAction` to `MemoryWatcher.ReadFailAction.DontUpdate`. `Calls` starts with `DontUpdate`. The log shows why a read failed.

They also work in your own `MemoryWatcherList` with `UpdateAll(game)`. Set the `Name` of a watcher to look it up there.

`Calls` counts from the 1st `Update()`, which patches the function in the game. `Exit()` and `Shutdown()` put the original code back. A function that 2 scripts patch can stay patched until the game exits. When the function can't be patched, the count stays at 0 and the log shows why.

## Pointer paths

| Start | Example |
|---|---|
| main module | `Watch<int>(0x1234, 0x10, 0x8)` |
| another module | `Watch<int>("game.dll", 0x1234, 0x10)` |
| address | `Watch<int>(address, 0x10)` |

The offsets work like in a LiveSplit `DeepPointer`. An address is an `IntPtr`, for example from a scan. A module has to be loaded before you create the watcher. `GetFunction` takes the same starts without any offsets after them.

## Memory and scans

```cs
// in init {}
IntPtr world = vars.AslHelp.Memory.ScanGlobal("48 8B 05 ?? ?? ?? ?? 48 85 C0", 3);
vars.AslHelp.Watchers["level"] = vars.AslHelp.Watch<int>(world, 0x30);
```

| `vars.AslHelp.Memory` | What it does |
|---|---|
| `Read<T>(path)` <br/> `ReadArray<T>(length, path)` <br/> `ReadString(length, type, path)` | reads right away |
| `ReadPointer(path)` | reads the pointer at the end of the path |
| `Deref(path)` | returns the address at the end of the path without reading there |
| `Write(value, path)` <br/> `WriteArray(values, path)` | writes right away |
| `Scan(signature, offset)` | returns the 1st match plus `offset` |
| `ScanGlobal(signature, offset)` | returns the global an instruction like `48 8B 05` uses |
| `ScanBranch(signature, offset)` | returns the target of a call or jump like `E8` |
| `ScanAll` <br/> `ScanAllGlobal` <br/> `ScanAllBranch` | returns every match, for a `foreach` |
| `ReadGlobal(address)` <br/> `ReadBranch(address)` | returns the global or target for the address of an operand |
| `MainModule` <br/> `Modules["game.dll"]` | a module with `Name`, `Path`, `Base` and `Size` |
| `Modules.ContainsKey("game.dll")` | whether the module is loaded |

A scan searches the main module, unless you pass a module name or an address and a size before the signature. The `offset` of a Global or Branch scan is the position of the 4-byte operand. If the instruction goes on after it, pass the number of those bytes as the last argument, like 1 for `80 3D ?? ?? ?? ?? 01`.

These calls throw when they fail. Every call with a path and every scan for 1 match also has a Try form that returns `false`, like `TryRead<int>(out hp, path)`.

## Unreal chains

A script for `asl-help-unreal` uses the game's own members instead of offsets. The [Unreal readme](src/AslHelp.Plugins.Unreal/readme.md) lists everything it can read.

```cs
var stats = vars.AslHelp.Unreal.GWorld.AuthorityGameMode.Stats;
vars.AslHelp.Watchers["hp"] = stats.Hp;
vars.AslHelp.Watchers["boss"] = stats.Bosses["final"];
```

## Versions

```cs
// in init {}
version = vars.AslHelp.Version;
switch (version)
{
    case "1.0":
        vars.AslHelp.Watchers["hp"] = vars.AslHelp.Watch<int>(0x1234, 0x10);
        break;
}
```

`Version` is the name of the 1st entry in the [`versions` option](#options) that matches the game. It throws when the option is empty. If nothing matches, it's `""` and the log shows the values for a new entry:

```text
[asl-help] version: none
[asl-help] hash: 9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08
[asl-help] memory size: 27439104
```

`GetHash("game.dll")` and `GetMemorySize("game.dll")` return the values of another module.

## Files

```cs
vars.GameLog = vars.AslHelp.WatchFile("output_log.txt"); // in init {}

return vars.GameLog.Contains("level loaded");            // in split {}
```

| Member | What it is |
|---|---|
| `Lines` | the lines the last update read |
| `Contains(text)` | whether any of them contains the text |
| `Current`, `Old` | the last line, and the last line before this update |

`vars.AslHelp.Update()` reads the new lines and skips what was in the file before `WatchFile`. A relative path starts in the folder of the script.

## Options

`vars.AslHelp.Initialize("game.jsonc")` reads the options from a file next to the script:

```jsonc
{
    "$schema": "https://raw.githubusercontent.com/asl-help/AslHelp.Plugins/main/schemas/plugin-options.schema.json",
    "gameName": "Game",
    "logFiles": [ { "path": "game.log", "logLevel": "debug" } ],
    "logLevel": "debug",
    "settings": {
        "splits": { "label": "Splits", "children": { "boss": { "label": "Boss", "enabled": false } } },
    },
    "versions": [
        { "version": "1.0", "hash": "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08" },
        { "version": "1.1", "memorySize": 27439104 },
    ],
}
```

| Option | Default | What it does |
|---|---|---|
| `gameName` | name of the script | name in the log lines |
| `logFiles` | none | log files with `path`, `logLevel`, `maxLines` (4096) and `linesToErase` (512) |
| `logLevel` | `information` | lowest level in the LiveSplit log |
| `settings` | none | settings by id with `label`, `enabled`, `toolTip` and `children` |
| `versions` | none | versions with a `hash`, a `memorySize` or both, checked on the main module or on `module` |

The levels are `trace`, `debug`, `information`, `warning`, `error` and `off`. A log file loses its oldest `linesToErase` lines when it grows past `maxLines`. An unknown key fails `Initialize`. The `$schema` line turns on completion in your editor.

The options also work without a file, like `Initialize(new { gameName = "Game" })`.

## Settings

```cs
vars.AslHelp.Settings.Add(new Dictionary<string, string> { { "splits", "Splits" } });
vars.AslHelp.Settings.Add(new object[,] { { "boss", false, "Boss", "splits", "Split on the boss." } });
```

A dictionary adds enabled settings by id and label. All rows of an array have the same columns. These combinations work:

- id, label
- id, enabled, parent
- id, enabled, label, parent
- id, enabled, label, parent, tool tip

Add settings in `startup {}` and a parent before its children. `settings["boss"]` reads them as usual.

## Logging

```cs
vars.LogFormat("hp: {0}, mp: {1}", current.hp, current.mp);
```

```text
[Game] hp: 5, mp: 1.5
```

`vars.Log` and `vars.LogFormat` write to the same place as `print`.

| `logLevel` | A line of the script |
|---|---|
| `information` | `[Game] hp: 5` |
| `debug` | `[info] [Game] hp: 5` |
| `trace` | `[info] [Game] hp: 5 (update @ Game.asl:42)` |

Warnings and errors always have their level, like `[warn] [asl-help]`.

`vars.AslHelp.LogToFile("game.log", "debug")` adds a log file in the folder of the script. Every log file also gets the errors of the script.

## Timer

| `vars.AslHelp` | What it does |
|---|---|
| `Timer.Phase` | `"NotRunning"`, `"Running"`, `"Paused"` or `"Ended"` |
| `AlertGameTime()` <br/> `AlertLoadless()` | asks to switch to game time |
| `AlertRealTime()` | asks to switch to real time |

`Timer` also has `Start`, `Split`, `Skip`, `Undo`, `Reset`, `Pause`, `Resume`, `UndoAllPauses` and `InitializeGameTime`. A 2nd `Pause` doesn't resume the timer like it does in LiveSplit. Call `Resume` for that.

Call the alerts in `startup {}`. They can take your own message and don't ask when the timer already uses that method.

## Debug the plugin

Build the repo, copy the plugin without its `.dll` extension and its `.pdb` from `artifacts/plugins/debug` and load both. Exceptions then show the lines of the plugin's source.

```cs
vars.AslHelp = Assembly.Load(
    File.ReadAllBytes("Components/asl-help-unreal"),
    File.ReadAllBytes("Components/asl-help-unreal.pdb")).CreateInstance("Plugin");
```

## License

[0BSD](license.md)
