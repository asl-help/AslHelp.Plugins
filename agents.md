# agents.md

## Commands

| Command | What it does |
|---|---|
| `just build` | Builds every project. |
| `just check` | Runs the encoding check, the format check, the build and the tests, the same as CI. Run it before every commit. |
| `just encoding` | Checks the encoding and the line endings of every tracked file. |
| `just format` | Formats every file in place. |
| `just test` | Runs every test, 1 test project at a time, because the LiveSplit and player tests start processes. |

If `just check` doesn't find the runtime, set `DOTNET_ROOT` to the .NET install, like `C:\Program Files\dotnet`.

The libraries in `src/` and their tests target `net4.8.1`, because LiveSplit runs scripts on .NET Framework 4.8.1. Build and test on Windows.

After a clone, get the LiveSplit submodule and the 2 submodules LiveSplit needs to build:

```sh
git submodule update --init lib/LiveSplit
git -C lib/LiveSplit submodule update --init lib/SpeedrunComSharp components/LiveSplit.ScriptableAutoSplit
```

`just format` and `just check` leave out `lib`, because LiveSplit keeps its own format.

Restore only uses nuget.org, because `nuget.config` clears the feeds and the package source mapping of any `nuget.config` in a parent folder.

## Rules

- Text files are UTF-8 without a BOM. Git stores them with LF line endings.
- Text that users read goes in the `SR.resx` of its project. `Microsoft.CodeAnalysis.ResxSourceGenerator` generates the `SR` class. It gets a property for each message and a `Format` method for each message with placeholders, like `SR.FormatFolderNotFound(path)`.
- `readme.md`, `changelog.md` and this file change in the same commit as the code they describe. `changelog.md` only lists changes to the libraries in `src/`.
- Commit subjects are lowercase and imperative. Commits don't have a body or trailers.

## Layout

- `lib/LiveSplit`: the LiveSplit submodule the plugins compile against.
- `eng/CheckEncoding.cs`: checks the encoding and the line endings. Don't change it in this repo only.
- A new project also goes into `AslHelp.Plugins.slnx`.
