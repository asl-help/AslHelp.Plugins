using AslHelp.Plugins.Tests;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace AslHelp.Plugins.Unreal.Tests;

/// <summary>
///     Provides the Unreal Engine 4.19 fixture player of the Engines repo under the machine-wide player lock.
/// </summary>
/// <remarks>
///     Create it, start the player and dispose it on the same thread, because a mutex belongs to the thread that took it.
/// </remarks>
internal sealed class FixturePlayer : IDisposable
{
    /// <summary>
    ///     The process name of the player, which a script passes to <c>state</c>.
    /// </summary>
    public const string ProcessName = "Fixture-Win64-Shipping";

    // Take the lock of the player tests of the Engines repo, so 2 test runs don't start players at the same time.
    private const string LockName = @"Global\AslHelp.Engines.Fixtures.Player";

    private const int MaxStarts = 3;

    // Set FIXTURES_UNREAL_PLAYER to the folder of the 4.19.2 x64 shipping player.
    private const string PlayerVariable = "FIXTURES_UNREAL_PLAYER";

    // Set FIXTURES_UNREAL_PROFILE to the profile document of that player, for the tests that pass it as an extra document.
    private const string ProfileVariable = "FIXTURES_UNREAL_PROFILE";

    private const string ReadyFileName = "FixtureReady.txt";

    // Wait up to 30 minutes, because a test run of the Engines repo can keep the lock that long.
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromMinutes(30);

    private static readonly TimeSpan _readyPollInterval = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan _readyTimeout = TimeSpan.FromMinutes(2);

    private readonly string _directory;
    private readonly Mutex _mutex;
    private readonly List<Process> _processes = [];

    private FixturePlayer(string directory, Mutex mutex)
    {
        _directory = directory;
        _mutex = mutex;
    }

    /// <summary>
    ///     Takes the player lock or skips the test when the variable isn't set or another run keeps the lock.
    /// </summary>
    /// <returns>
    ///     The player, which keeps the lock until it's disposed.
    /// </returns>
    public static FixturePlayer Lock()
    {
        string? player = Environment.GetEnvironmentVariable(PlayerVariable);

        Assume.That(player is not null && Directory.Exists(player), $"Set {PlayerVariable} to the 4.19.2 x64 shipping player to run this test.");
        Assume.That(Environment.Is64BitProcess, "Run this test in a 64-bit process, because the player is x64.");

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

        return new(Path.Combine(player!, "Fixture", "Binaries", "Win64"), mutex);
    }

    /// <summary>
    ///     Gets the full path of the profile document of the player or skips the test when the variable isn't set.
    /// </summary>
    /// <returns>
    ///     The path.
    /// </returns>
    public static string RequireProfilePath()
    {
        string? profilePath = Environment.GetEnvironmentVariable(ProfileVariable);

        Assume.That(
            profilePath is not null && File.Exists(profilePath),
            $"Set {ProfileVariable} to the profile document of that player to run this test.");

        return profilePath!;
    }

    /// <summary>
    ///     Starts the player and waits until the fixture is ready.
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
        string readyPath = Path.Combine(_directory, ReadyFileName);
        ProcessStartInfo startInfo = new(Path.Combine(_directory, ProcessName + ".exe"), "-nullrhi -nosound") { UseShellExecute = false };

        for (int attempt = 1; ; attempt++)
        {
            var started = DateTime.UtcNow;
            var process = Process.Start(startInfo)!;
            _processes.Add(process);

            if (WaitForReadyFile(process, readyPath, started))
            {
                return process;
            }

            string message = process.HasExited
                ? $"The player exited before it wrote {ReadyFileName} on each of {MaxStarts} starts."
                : $"The player didn't write {ReadyFileName} within {_readyTimeout} on each of {MaxStarts} starts.";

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

    // Wait for a ready file written after the start, because the file of an earlier run stays next to the executable.
    private static bool WaitForReadyFile(Process process, string readyPath, DateTime started)
    {
        var clock = Stopwatch.StartNew();

        while (!File.Exists(readyPath) || File.GetLastWriteTimeUtc(readyPath) < started)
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
