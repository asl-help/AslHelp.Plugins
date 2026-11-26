# AslHelp.Plugins

This repo contains the plugins that a LiveSplit script loads to read a game's memory. They're built on [AslHelp.Memory](https://github.com/asl-help/AslHelp.Memory) and [AslHelp.Engines](https://github.com/asl-help/AslHelp.Engines).

## Script

Each engine plugin is 1 dll in LiveSplit's `Components` folder with a `Plugin` type in it. A script uses it like this:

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
    vars.Helper.Watchers["hp"] = /* a watcher or a chain of the engine */;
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
| `Update()` | 1st line of `update {}` | Starts the next tick. A watcher reads at most once per tick and only when the script or `MapTo` uses it. |
| `Watchers.MapTo(current)` | `update {}` | Writes the value of each watcher into `current`, so `current.hp` works. |
| `Exit()` | `exit {}` | Closes the game's memory and removes the watchers. |
| `Shutdown()` | `shutdown {}` | Does the same as `Exit()` and stops every later game read. |
| `Game = null` | any action | Makes LiveSplit look for the process again and run `init {}` again, like for a launcher with the game's name. Return right after it. |

`vars.Helper.Watchers["hp"]` returns the watcher. It has `Current`, `Old`, `Changed`, `ChangedTo(value)`, `ChangedFrom(value)`, `Check(compare)`, `Enabled` and `FailAction`.

The plugin also removes the watchers when the game process changes, so a script without `Exit()` still works.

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

`game.jsonc` is JSON with comments and trailing commas. An unknown key fails `Initialize`. Point `"$schema"` at `schemas/plugin-options.schema.json` to get completion in an editor. An engine plugin adds its own keys.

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
