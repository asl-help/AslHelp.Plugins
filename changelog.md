# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/2.0.0/), and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added
- Added `GetFunction` for a function at an offset into the main module, an offset into a module or an address. Its `Calls` is a `PluginWatcher<long>` with the number of calls since the 1st update, like `Watchers["saves"] = GetFunction("game.dll", 0x1234).Calls`.

### Changed
- The plugins build on AslHelp.Memory and AslHelp.Memory.Patching 1.0.0-preview.4.

## [1.0.0-preview.3] - 2026-12-22

### Added
- Added brackets for a member whose name isn't a C# identifier, like `stats["Is Dead?"]`. After a map, text in brackets is still a key.
- Added `TryRead(out hp, chain)` and `TryRead<int>(out hp, chain)` for a chain that may not read yet. They read the chain once like `Read`, but return `false` instead of throwing for a misspelled member or a null object on the way.

### Changed
- **Breaking:** Made every lookup of a package, a class, a subsystem, a property or a member case-sensitive. `stats.hp` doesn't find `Hp` and `items.count` doesn't read the number of items.
- **Breaking:** Made `WatchArray<T>` return a `PluginArrayWatcher<T>` instead of a `PluginWatcher`, so `Current` and `Old` are arrays without a cast.
- Made `Initialize` accept the options of an object in any casing, like `new { GameName = "Game" }`. Options files still need the exact spelling.
- Made the information lines of a log at the information level leave out `[info]`, like `[Game] hp: 5`. Warnings and errors still have their level. At `debug` and `trace`, every line has it.
- The plugins build on AslHelp.Engines 1.0.0-preview.5.

### Removed
- **Breaking:** Removed `Load()`, because the watchers don't need a setup step. Delete the call from `init {}`.

## [1.0.0-preview.2] - 2026-12-18

### Added
- `AslHelp.Plugins.Plain` (`asl-help-plain`) is the plugin for a game without an engine plugin. It has the memory, the watchers, the scans, the versions, the files, the options, the settings, the logs and the timer of `PluginBase`. A script loads it with `Assembly.Load(File.ReadAllBytes("Components/asl-help-plain"))`.

## [1.0.0-preview.1] - 2026-12-17

### Added
- `AslHelp.Plugins` with `PluginBase`. Every engine plugin derives from it. A script calls `Initialize`, `Update`, `Load`, `Exit` and `Shutdown` in its actions and sets `Game` to `null` to make LiveSplit look for the process again.
- `PluginBase.Watchers` (`WatcherRegistry`) keeps the watchers of a script by name. It takes a LiveSplit watcher or an `IWatcherSource` and returns LiveSplit watchers. `Update()` updates them in 1 round and `MapTo(current)` writes every value into `current`. A watcher that throws doesn't stop the round. `Update()` throws the 1st exception again once every watcher updated. It also has `ResetAll()` like a LiveSplit `MemoryWatcherList`.
- `IEngine<TSurface>` and `AttachedEngine<TSurface>` for an engine plugin that attaches its surface once per game process. `AttachedEngine` tries a failed attach again 64 uses later and an attach that failed with `AttachNotReadyError` on the next use. `PluginBase.Logger` is the logger of the plugin for the engine library.
- `Initialize(optionsPath)` reads a JSON options file with comments beside the script and `Initialize(options)` takes an anonymous object with the same keys. The base options are `gameName`, `logLevel`, `logFiles` and `settings`. An engine plugin adds its own with `AddOptions<TOptions>()`. A key like `"unreal:version"` in the file sets 1 option inside `unreal`. The same file can't also write out `unreal`. A key written twice reads its last value, like in System.Text.Json.
- `logLevel` and `unreal.configuration` take a number, also inside a string, or a name in any case, with or without blanks around it.
- `Log`, `LogFormat` and `LogToFile`. `Initialize` also sets `vars.Log` and `vars.LogFormat` of the script. `Log` writes `value.ToString()` and an empty line for `null`. A line of the script is under the game name and a line of the plugin under `asl-help`. At the `trace` level a line of the script ends with its action and its line, like `(update @ Game.asl:42)`. `linesToErase` of a log file has to be at least a sixteenth of `maxLines`. AslHelp.Memory writes its lines under `asl-help` too, like a failed read at the `trace` level.
- An error in an action of the script shows the frames of the code that threw instead of the `CallSite` and `CompiledScript` frames of LiveSplit. The log files of the script get the error too.
- `Settings.Add` takes a dictionary of labels or a table with rows of (id), (id, label), (id, enabled, parent), (id, enabled, label, parent) or (id, enabled, label, parent, toolTip).
- `Timer` starts, splits, pauses and resets the LiveSplit timer. `AlertGameTime`, `AlertLoadless` and `AlertRealTime` offer to switch the timing method.
- `Watch<T>`, `WatchArray<T>` and `WatchString` take a pointer path that starts at an offset into the main module, an offset into a module or an address and return LiveSplit watchers (`PluginWatcher<T>`, `PluginWatcher`, `PluginStringWatcher`), so a script can mix them with its own watchers in a `MemoryWatcherList`. `Watch(source)` does the same for a chain. Each update of a watcher is 1 read, so a list of the script only needs `UpdateAll(game)`. `WatchString` and `Memory.ReadString` take the `ReadStringType` of LiveSplit and count the length in units of the encoding, not in bytes.
- `Memory` reads and writes the game right away at the end of the same paths, follows a path with `Deref`, lists its modules with `Modules`, has the `PointerSize` of the game and scans for signatures. `TryRead`, `TryReadArray`, `TryReadPointer`, `TryReadString`, `TryDeref`, `TryWrite`, `TryWriteArray`, `TryScan`, `TryScanGlobal` and `TryScanBranch` return `false` instead of throwing when the game, the module, the path or the read fails. `ScanGlobal` and `ScanBranch` scan and return the address that the found instruction points at. They and their other forms skip a match whose operand doesn't read and go on to the next match. `ReadGlobal` and `ReadBranch` do the read for an address. `ScanAll`, `ScanAllGlobal` and `ScanAllBranch` read the memory while a `foreach` enumerates the matches. The last argument of the Global and Branch methods and of `ReadGlobal` and `ReadBranch` is the number of bytes of the instruction after its 4-byte operand, 0 when it has none.
- `Version` returns the name of the 1st entry of the `versions` list whose hash and memory size match the game. 2 entries can have the same name. `GetHash` and `GetMemorySize` return the hash and the memory size of a module.
- `WatchFile` returns a LiveSplit watcher of a text file. `Current` is the last line and `Lines` the lines of the latest update.
- `AslHelp.Plugins.Unreal` (`asl-help-unreal`) reads games of Unreal Engine 3, 4 and 5. It reads the engine version from the executable and picks one of the profile documents it ships. The `unreal` option takes `version` (like `4.27.2` or `3.8225` for a UDK build), `configuration` and `profiles` (more documents by path, which win over the shipped documents). When no document lists the minor of the game, the plugin takes the document of the nearest lower version and logs a warning. The lines of the engine library go to the log of the script under `asl-help`.
- `Unreal.GWorld`, `GEngine` and `GetSubsystem(name)` return member chains. `GetPackage(name)` and `GetPackages()` return packages with `GetClass`, `GetClasses` and each class as a member. A class has `GetProperty`, `GetProperties`, `GetInstances` and `GetDerivedClasses`. `EngineVersion` and `ProfileName` return the detected version and the picked document.
- `MemberChain` lets a script write any `IMemberPath` as code (`root.Player.Items[2]`) and register it in `Watchers`. A step doesn't read the game, so a misspelled member fails the 1st read and its watcher logs it as an error. `Count` after an array, a set or a map reads the number of its items. A struct value reaches `current` with its members by name (`StructMembers`) and an object as an `IntPtr`, from any watcher source and also inside an array, a set or a map. A map with objects or structs as its keys or values reaches a script as a `Dictionary<object, object>`. `DynamicMembers` is the base for other values with members by name.
- `PluginBase.Log(LogLevel, value)` writes a line at any level under `asl-help`, like a warning of an engine plugin.
- `asl-help-unreal` is 1 merged file that a script loads with `Assembly.Load(File.ReadAllBytes("Components/asl-help-unreal"))`.
- The watchers of the plugin log why a read failed, once per reason. A member that doesn't fit the class in the game logs an error. A read that fails sets the value to 0 or `null`, because the `FailAction` of these watchers starts at `SetZeroOrNull` and not at the `DontUpdate` of LiveSplit.
- `Read(chain)` and `Read<T>(chain)` read a chain once.
- The members of a struct value match ignoring case, but the exact name wins.
- `PluginBase.ScriptFolder` returns the folder of the script to an engine plugin.
- The plugins build on AslHelp.Memory and AslHelp.Engines 1.0.0-preview.3, AslHelp.Results, AslHelp.Logging and AslHelp.Options 1.0.0-preview.2 and System.Text.Json 10.0.16.

[Unreleased]: https://github.com/asl-help/AslHelp.Plugins/compare/1.0.0-preview.3...HEAD
[1.0.0-preview.3]: https://github.com/asl-help/AslHelp.Plugins/compare/1.0.0-preview.2...1.0.0-preview.3
[1.0.0-preview.2]: https://github.com/asl-help/AslHelp.Plugins/compare/1.0.0-preview.1...1.0.0-preview.2
[1.0.0-preview.1]: https://github.com/asl-help/AslHelp.Plugins/releases/tag/1.0.0-preview.1
