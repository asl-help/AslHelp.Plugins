set windows-shell := ["pwsh", "-NoLogo", "-NoProfile", "-Command"]

# List the recipes.
default:
    @just --list

# Build every project.
build:
    dotnet build

# Run every test, 1 test project at a time, because the LiveSplit and player tests start processes.
test:
    dotnet test -m:1

# Format every file in place, except lib, because the LiveSplit submodule keeps its own format.
format:
    dotnet format --severity info --exclude lib

# Check the encoding and the line endings of every tracked file, as CI does.
encoding:
    dotnet eng/CheckEncoding.cs

# Run the encoding check, the format check, the build and the tests, the same as CI.
check: encoding
    dotnet format --severity info --verify-no-changes --exclude lib
    dotnet build --no-incremental
    dotnet test --no-build -m:1
