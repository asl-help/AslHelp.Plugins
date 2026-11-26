# agents.md

## Commands

| Command | What it does |
|---|---|
| `just build` | Builds every project. |
| `just check` | Runs the encoding check, the format check, the build and the tests, the same as CI. Run it before every commit. |
| `just encoding` | Checks the encoding and the line endings of every tracked file. |
| `just format` | Formats every file in place. |
| `just test` | Runs every test. |

If `just check` doesn't find the runtime, set `DOTNET_ROOT` to the .NET install, like `C:\Program Files\dotnet`.

The libraries in `src/` and their tests target `net4.8.1`, because LiveSplit runs scripts on .NET Framework 4.8.1. Build and test on Windows.

`AslHelp.Engines` isn't on nuget.org, so restore needs a `nuget.config` in the parent folder of the repo that points at a local folder feed with the package. CI can't restore it.

## Rules

- Text files are UTF-8 without a BOM. Git stores them with LF line endings.
- Text that users read goes in the `SR.resx` of its project. `Microsoft.CodeAnalysis.ResxSourceGenerator` generates the `SR` class. It gets a property for each message and a `Format` method for each message with placeholders, like `SR.FormatFolderNotFound(path)`.
- A call a script makes in the wrong place throws an `InvalidOperationException` with a short message, like `Initialize() only works in startup {}, not in init.` Code under the script surface returns `Result` or `Result<T>` for expected failures, with 1 error record per concern in `Errors/`.
- The repo doesn't reference LiveSplit. `Hosting/LiveSplitScriptHost` and `Hosting/LiveSplitTimer` are the only types that use it, through reflection. They read:
  - the nearest stack frame of a `CompiledScript` method, to find the compiled action
  - `Application.OpenForms["TimerForm"]`
  - the properties `TimerForm.CurrentState`, `LiveSplitState.Run`, `Run.AutoSplitter`, `AutoSplitter.Component`, `LiveSplitState.Layout`, `Layout.Components`, `LiveSplitState.Form`, `LiveSplitState.CurrentPhase`, `LiveSplitState.CurrentTimingMethod`, `ASLComponent.Script`, `ASLScript.Vars`, `ASLMethod.Module`, `ASLMethod.Name`, `ASLSettings.Settings` and `ComponentSettings.ScriptPath`
  - the private fields `ASLScript._methods`, `ASLScript._game` and `ASLScript._settings` and the public field `ASLSettings.Builder`
  - the methods `ASLComponent.GetSettingsControl(LayoutMode)`, `ASLSettings.AddSetting(string, bool, string, string)` and `ASLSettingsBuilder.SetToolTip(string, string)`
  - `LiveSplit.Model.TimerModel`, created over the state, with `CurrentState`, `Start()`, `Split()`, `SkipSplit()`, `UndoSplit()`, `Reset()`, `Pause()`, `UndoAllPauses()` and `InitializeGameTime()`

  The master branch of LiveSplit has all of them. The plugin targets that branch and nothing tests a LiveSplit release. A missing one throws with the type and member in the message. The action is the `Name` of the `ASLMethod` whose module has that frame, so `split {}` reads as `split`.
- `PluginBase` registers its own `Options/PluginOptions` through `AddOptions`, the same call an engine plugin makes. Each options part binds the root keys of its type and 2 parts can't share a key. `Initialize` binds every part and checks its values first. Then it opens the log files, adds the settings and writes `vars`. A failure on the way closes the opened files and leaves `vars` alone.
- The options check of Shared doesn't check the values of a dictionary, so `Versions/GameVersions` checks the entries of `versions` itself in `Initialize`.
- The script surface only takes and returns `IntPtr`, strings, numbers, arrays and plugin types with members like those, because a script can't refer to a type of the plugin or of AslHelp.Memory. A number is an offset in the main module and an `IntPtr` is an address. The overloads of a verb differ by the type of their 1st location argument, so the binder of `dynamic` picks 1 of them. `ScriptCompilerTests` checks every form under C# 5.
- `PluginMemory` and `GameVersions` belong to 1 game process. The plugin closes the memory, resets the versions and reads every file watcher from the top again when the process changes. `PluginMemory` caches each module it found and lists the modules again only on a miss.
- `PluginBase.RenderOptionsSchema()` renders `schemas/plugin-options.schema.json` from the options types. `OptionsSchemaTests` fails when it's out of date and writes the new text next to the test assembly to copy over.
- Options, logging and the log file come from `AslHelp.Shared` 0.1.0-alpha.2 (`OptionsBinder`, `OptionsValidator`, `OptionsSchemaExporter`, `Choice`, `Logger`, `FileSink`). The main branch of Shared renamed some of these types, so rename them in this repo when you update the package.
- Log lines of the plugin are `label: value`, like `log file: C:\scripts\game.log`. A line of a script is the value the script passes.
- `Update()` and the reads of value watchers (`Watch<T>`) don't allocate once the values stop changing. String and array watchers of AslHelp.Memory alpha.1 allocate a new string or array on every read. `PluginBaseTests.Update_InTheSteadyState_AllocatesNothing` and `Update_WithPointerWatchersInTheSteadyState_AllocatesNothing` check it. `FileWatcherTests.Lines_AnUnchangedFile_AllocatesNothing` checks the same for a file that doesn't change.
- The LiveSplit tests only run when `PLUGINS_LIVESPLIT` is the folder of a Debug build of LiveSplit with `LiveSplit.exe` in it. A Release build registers the LiveSplit file types through a UAC prompt on start, so don't use one. The tests copy the folder to a temp folder, start `LiveSplit.exe` with a layout of 3 scripts and load the test assembly as the plugin. They also compile `PluginsTarget.exe` with the compiler of .NET Framework and start it before LiveSplit. The 3rd script attaches to it, watches a pointer path, scans its main module and detects its version by hash. The tests kill it at the end. The plugin needs a newer System.Text.Json patch than LiveSplit ships, so the tests copy the System.Text.Json assemblies of the tests over the ones of LiveSplit and widen their redirects in the copied `LiveSplit.exe.config`. A real LiveSplit install keeps its older System.Text.Json, so a shipped plugin has to come with its own System.Text.Json assemblies.
- `readme.md`, `changelog.md` and this file change in the same commit as the code they describe. `changelog.md` only lists changes to the libraries in `src/`.
- Commit subjects are lowercase and imperative. Commits don't have a body or trailers.

## Layout

- `src/AslHelp.Plugins`: the base of every engine plugin. `PluginBase` runs the lifecycle of a script and `AttachedEngine<TSurface>` attaches an `IEngine<TSurface>` once per game process. `PluginMemory` is the raw memory surface of a script over AslHelp.Memory. The folders `Errors/`, `Hosting/`, `Logging/`, `Options/`, `Settings/`, `Timing/`, `Versions/` and `Watching/` are namespaces. It doesn't contain any engine code or a `Plugin` type.
- An engine plugin is its own project that defines the entry type `Plugin` in the global namespace, which a script creates with `Assembly.Load(File.ReadAllBytes(path)).CreateInstance("Plugin")`.
- `schemas/`: JSON schemas of the options files.
- `test/<Project>.Tests`: tests of a project. `test/AslHelp.Plugins.Tests/Plugin.cs` is the `Plugin` type of the LiveSplit tests.
- `eng/CheckEncoding.cs`: checks the encoding and the line endings. Don't change it in this repo only.
- A new project also goes into `AslHelp.Plugins.slnx`.
