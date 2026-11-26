# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/2.0.0/), and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added
- `AslHelp.Plugins` with `PluginBase`. Every engine plugin derives from it. A script calls `Initialize`, `Update`, `Load`, `Exit` and `Shutdown` in its actions and sets `Game` to `null` to make LiveSplit look for the process again.
- `PluginBase.Watchers` registers a `Watcher` or an `IWatcherSource` by name and `MapTo(current)` writes every value into `current`.
- `IEngine<TSurface>` and `AttachedEngine<TSurface>` for an engine plugin that attaches its surface once per game process.
- `Initialize(optionsPath)` reads a JSON options file with comments beside the script and `Initialize(options)` takes an anonymous object with the same keys. The base options are `gameName`, `logLevel`, `logFiles` and `settings`. An engine plugin adds its own with `AddOptions<TOptions>()`.
- `Log`, `LogFormat` and `LogToFile`. `Initialize` also sets `vars.Log` and `vars.LogFormat` of the script.
- `Settings.Add` takes a dictionary of labels or a table with id, label, parent, enabled and toolTip.
- `Timer` starts, splits, pauses and resets the LiveSplit timer. `AlertGameTime`, `AlertLoadless` and `AlertRealTime` offer to switch the timing method.
- `Watch<T>`, `WatchArray<T>`, `WatchString` and `WatchStringUtf16` create watchers of a pointer path that starts at an offset in the main module, an offset in a module or an address.
- `Memory` reads the game right away, lists its modules and scans for signatures. `ReadGlobal` and `ReadBranch` read the address that a found instruction points at.
- `Version` returns the 1st entry of the new `versions` option whose hash and memory size match the game. `GetHash` and `GetMemorySize` return the hash and the memory size of a module.
- `WatchFile` watches a text file and gives the lines the game appended since the last tick.

[Unreleased]: https://github.com/asl-help/AslHelp.Plugins/commits/main
