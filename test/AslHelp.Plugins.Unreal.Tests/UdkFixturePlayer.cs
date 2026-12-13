using AslHelp.Plugins.Tests;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace AslHelp.Plugins.Unreal.Tests;

/// <summary>
///     Provides the UDK 2010-09 fixture player of the Engines repo under the machine-wide player lock.
/// </summary>
/// <remarks>
///     Create it, start the player and dispose it on the same thread, because a mutex belongs to the thread that took it.
///     The player is a 32-bit server that writes its log into its own folder. A start only reads a log written after it,
///     so the helper doesn't write to the folder of the player.
/// </remarks>
internal sealed class UdkFixturePlayer : IDisposable
{
    /// <summary>
    ///     The process name of the player, which a script passes to <c>state</c>.
    /// </summary>
    public const string ProcessName = "UDK";

    private const string BinariesPath = @"Binaries\Win32";

    // Take the lock of the player tests of the Engines repo, so 2 test runs don't start players at the same time.
    private const string LockName = @"Global\AslHelp.Engines.Fixtures.Player";

    private const string LogPath = @"UDKGame\Logs\Launch.log";
    private const string MapsPath = @"UDKGame\Content\Maps";
    private const int MaxStarts = 3;

    // Set FIXTURES_UNREAL3_PLAYER to the folder of the UDK 2010-09 player.
    private const string PlayerVariable = "FIXTURES_UNREAL3_PLAYER";

    private const string ReadyLine = "ScriptLog: Fixture ready";

    // Wait up to 30 minutes, because a test run of the Engines repo can keep the lock that long.
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromMinutes(30);

    private static readonly TimeSpan _readyPollInterval = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan _readyTimeout = TimeSpan.FromMinutes(2);

    private readonly Mutex _mutex;
    private readonly string _player;
    private readonly List<Process> _processes = [];

    private UdkFixturePlayer(string player, Mutex mutex)
    {
        _player = player;
        _mutex = mutex;
    }

    /// <summary>
    ///     Takes the player lock or skips the test when the variable isn't set or another run keeps the lock.
    /// </summary>
    /// <returns>
    ///     The player, which keeps the lock until it's disposed.
    /// </returns>
    public static UdkFixturePlayer Lock()
    {
        string? player = Environment.GetEnvironmentVariable(PlayerVariable);

        Assume.That(player is not null && Directory.Exists(player), $"Set {PlayerVariable} to the UDK 2010-09 player to run this test.");

        Mutex mutex = new(initiallyOwned: false, LockName);
        try
        {
            if (!mutex.WaitOne(_lockTimeout))
            {
                mutex.Dispose();
                Assert.Ignore($"Another test run kept the player lock for {_lockTimeout}.");
            }
        }
        catch (AbandonedMutexException)
        {
            // Count an abandoned mutex as taken, because its holder died and the wait gave it to this thread.
        }

        return new(player!, mutex);
    }

    /// <summary>
    ///     Starts the server on the 1st map and waits for the ready line of the fixture in its log.
    /// </summary>
    /// <remarks>
    ///     Starts the player up to 3 times when it exits early or doesn't get ready, because the live tests of the Engines repo
    ///     can use the same player without the lock.
    /// </remarks>
    /// <returns>
    ///     The process, which <see cref="Dispose"/> ends.
    /// </returns>
    public Process Start()
    {
        string directory = Path.Combine(_player, BinariesPath);
        string logPath = Path.Combine(_player, LogPath);
        string arguments = $"server {FirstMap(_player)}?game=Fixture.FixtureGame -unattended -nullrhi -FORCELOGFLUSH";
        ProcessStartInfo startInfo = new(Path.Combine(directory, ProcessName + ".exe"), arguments)
        {
            UseShellExecute = false,
            WorkingDirectory = directory,
        };

        for (int attempt = 1; ; attempt++)
        {
            var started = DateTime.UtcNow;
            var process = Process.Start(startInfo)!;
            _processes.Add(process);

            if (WaitForReadyLine(process, logPath, started))
            {
                return process;
            }

            string message = process.HasExited
                ? $"The player exited before it logged '{ReadyLine}' on each of {MaxStarts} starts."
                : $"The player didn't log '{ReadyLine}' within {_readyTimeout} on each of {MaxStarts} starts.";

            LiveSplitFolder.Stop(process);
            Assert.That(attempt, Is.LessThan(MaxStarts), message);
        }
    }

    /// <summary>
    ///     Ends every started player and gives the lock back.
    /// </summary>
    public void Dispose()
    {
        try
        {
            foreach (var process in _processes)
            {
                LiveSplitFolder.Stop(process);
                process.Dispose();
            }
        }
        finally
        {
            _mutex.ReleaseMutex();
            _mutex.Dispose();
        }
    }

    // Take the 1st map in ordinal order of its path, like the fixtures tool does.
    private static string FirstMap(string player)
    {
        string first = Directory.GetFiles(Path.Combine(player, MapsPath), "*.udk", SearchOption.AllDirectories)
            .OrderBy(static map => map, StringComparer.Ordinal)
            .First();

        return Path.GetFileNameWithoutExtension(first);
    }

    // Read the log with every share flag, because the server keeps it open for writing. Skip a log of an earlier run,
    // because its ready line would count as this run's. A log that the server moves or keeps locked between 2 calls counts as not ready yet.
    private static bool HasReadyLine(string logPath, DateTime started)
    {
        try
        {
            if (!File.Exists(logPath) || File.GetLastWriteTimeUtc(logPath) < started)
            {
                return false;
            }

            using FileStream stream = new(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using StreamReader reader = new(stream);

            while (reader.ReadLine() is { } line)
            {
                if (line.EndsWith(ReadyLine, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
        catch (IOException)
        {
            return false;
        }
    }

    // Wait for the ready line and return false when the player exits before it or doesn't log it in time.
    private static bool WaitForReadyLine(Process process, string logPath, DateTime started)
    {
        var clock = Stopwatch.StartNew();

        while (!HasReadyLine(logPath, started))
        {
            if (process.HasExited || clock.Elapsed > _readyTimeout)
            {
                return false;
            }

            Thread.Sleep(_readyPollInterval);
        }

        return true;
    }
}
