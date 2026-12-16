using NUnit.Framework;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security;

namespace AslHelp.Plugins.Tests;

/// <summary>
///     Provides the steps of a test that runs scripts in a copy of a Debug build of LiveSplit.
/// </summary>
internal static class LiveSplitFolder
{
    /// <summary>
    ///     The environment variable with the folder of a Debug build of LiveSplit with <c>LiveSplit.exe</c> in it.
    /// </summary>
    public const string BuildVariable = "PLUGINS_LIVESPLIT";

    /// <summary>
    ///     Gets the folder of the LiveSplit build or skips the test when <see cref="BuildVariable"/> isn't set.
    /// </summary>
    /// <returns>
    ///     The folder.
    /// </returns>
    public static string BuildFolder()
    {
        string? liveSplit = Environment.GetEnvironmentVariable(BuildVariable);
        Assume.That(
            liveSplit is not null && File.Exists(Path.Combine(liveSplit, "LiveSplit.exe")),
            $"Set {BuildVariable} to the folder of a Debug build of LiveSplit to run these tests.");

        return liveSplit!;
    }

    /// <summary>
    ///     Copies the LiveSplit build, so a test never changes the build itself.
    /// </summary>
    /// <param name="build">The folder of the build.</param>
    /// <param name="target">The folder of the copy.</param>
    public static void Copy(string build, string target)
    {
        CopyFolder(build, target);

        // Write an empty auto splitter list because LiveSplit shows a download dialog in the constructor of its window when
        // the list is missing or older than 2 hours. The scripts already run while that dialog is open, before the window exists.
        File.WriteAllText(Path.Combine(target, "LiveSplit.AutoSplitters.xml"), "<AutoSplitters />");
    }

    /// <summary>
    ///     Creates the text of a layout with 1 script component per script.
    /// </summary>
    /// <param name="scriptPaths">The full paths of the scripts.</param>
    /// <returns>
    ///     The text of the layout file.
    /// </returns>
    public static string Layout(params string[] scriptPaths)
    {
        return $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <Layout version="1.6.1">
              <Mode>Vertical</Mode>
              <X>100</X>
              <Y>100</Y>
              <VerticalWidth>300</VerticalWidth>
              <VerticalHeight>200</VerticalHeight>
              <HorizontalWidth>-1</HorizontalWidth>
              <HorizontalHeight>-1</HorizontalHeight>
              <Settings />
              <Components>
                {string.Concat(scriptPaths.Select(Component))}
              </Components>
            </Layout>
            """;
    }

    /// <summary>
    ///     Starts the copy of LiveSplit with a layout.
    /// </summary>
    /// <param name="liveSplit">The folder of the copy.</param>
    /// <param name="layoutPath">The full path of the layout file.</param>
    /// <returns>
    ///     The process.
    /// </returns>
    public static Process Start(string liveSplit, string layoutPath)
    {
        ProcessStartInfo startInfo = new(Path.Combine(liveSplit, "LiveSplit.exe"), $"-l \"{layoutPath}\"")
        {
            UseShellExecute = false,
            WorkingDirectory = liveSplit,
        };

        return Process.Start(startInfo)!;
    }

    // Catch the throw of a process that exits before or during the kill, because Kill throws for it on .NET Framework.
    /// <summary>
    ///     Ends a process and waits for it.
    /// </summary>
    /// <param name="process">The process.</param>
    public static void Stop(Process process)
    {
        try
        {
            process.Kill();
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
        {
        }

        process.WaitForExit();
    }

    // Share the write, because a script or a log file appends to the file while the test reads it.
    /// <summary>
    ///     Reads the lines of a file that a script or a log file writes to.
    /// </summary>
    /// <param name="path">The path of the file.</param>
    /// <returns>
    ///     The lines or an empty array when the file doesn't exist yet.
    /// </returns>
    public static string[] ReadLines(string path)
    {
        if (!File.Exists(path))
        {
            return [];
        }

        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using StreamReader reader = new(stream);

        return reader.ReadToEnd().Split(["\r\n"], StringSplitOptions.RemoveEmptyEntries);
    }

    private static void CopyFolder(string source, string target)
    {
        Directory.CreateDirectory(target);

        foreach (string file in Directory.GetFiles(source))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
        }

        foreach (string folder in Directory.GetDirectories(source))
        {
            CopyFolder(folder, Path.Combine(target, Path.GetFileName(folder)));
        }
    }

    private static string Component(string scriptPath)
    {
        return $"""
            <Component>
              <Path>LiveSplit.ScriptableAutoSplit.dll</Path>
              <Settings>
                <Version>1.5</Version>
                <ScriptPath>{SecurityElement.Escape(scriptPath)}</ScriptPath>
                <Start>True</Start>
                <Reset>True</Reset>
                <Split>True</Split>
                <CustomSettings />
              </Settings>
            </Component>
            """;
    }
}
