using AslHelp.Logging;
using AslHelp.Memory;
using AslHelp.Memory.Patching;
using AslHelp.Plugins.Errors;
using AslHelp.Plugins.Logging;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;

namespace AslHelp.Plugins.Functions;

/// <summary>
///     Patches the functions of 1 game process on the 1st read of their calls and puts the original code back on
///     <see cref="Dispose"/>.
/// </summary>
/// <remarks>
///     The patch of a function stays in the game when its watchers are gone, because a <see cref="PatchSession"/> only removes
///     all of its patches at once.
/// </remarks>
internal sealed class CallCounters : IDisposable
{
    // The counter of each patched function by its entry, or the error of a function that can't be patched.
    private readonly Dictionary<Address, Result<CallCounter>> _counters = [];
    private readonly Process _game;
    private readonly PluginLog _log;
    private readonly IMemoryPatcher _memory;
    private readonly PatchSession _session;

    /// <summary>
    ///     Initializes a new instance of the <see cref="CallCounters"/> class.
    /// </summary>
    /// <param name="memory">The opened memory of the game process, which has to stay open until <see cref="Dispose"/>.</param>
    /// <param name="game">The game process.</param>
    /// <param name="log">The log of the plugin.</param>
    public CallCounters(IMemoryPatcher memory, Process game, PluginLog log)
    {
        _game = game;
        _log = log;
        _memory = memory;
        _session = new(memory, log.PluginLogger);
    }

    /// <summary>
    ///     Reads the number of calls of a function since the plugin patched it. The 1st read of a function patches it.
    /// </summary>
    /// <remarks>
    ///     An entry that can't be read is tried again on the next call. A function that can't be patched keeps its error for the
    ///     game process, because each try allocates memory in the game and can suspend its threads.
    /// </remarks>
    /// <param name="entry">The address of the 1st instruction of the function.</param>
    /// <param name="function">The text of the function in the log.</param>
    /// <returns>
    ///     The number of calls, a <see cref="FunctionError"/> or the error of the read.
    /// </returns>
    public Result<long> ReadCount(Address entry, string function)
    {
        // Cut the address to the pointer size of the game, so a sign-extended 32-bit address finds the same counter.
        entry = _memory.Layout.Truncate(entry);

        if (!_counters.TryGetValue(entry, out var counter))
        {
            if (_memory.Read(entry, stackalloc byte[1]).TryUnwrapErr(out var readError))
            {
                return FunctionError.EntryUnreadable(function, readError.Message);
            }

            counter = CountCalls(entry, function);
            _counters.Add(entry, counter);
        }

        if (!counter.TryUnwrap(out var patched, out var error) || !patched.ReadCount().TryUnwrap(out ulong count, out error))
        {
            return error;
        }

        return unchecked((long)count);
    }

    /// <summary>
    ///     Puts the original code of every patched function back, unless the game exited.
    /// </summary>
    public void Dispose()
    {
        // Skip the session of an exited game, because the session logs a warning for each function that it can't restore.
        if (!HasGameExited())
        {
            _session.Dispose();
        }
    }

    private Result<CallCounter> CountCalls(Address entry, string function)
    {
        if (!_session.CountCalls(entry).TryUnwrap(out var counter, out var error))
        {
            return FunctionError.NotPatched(function, error.Message);
        }

        _log.Write(LogLevel.Debug, "patched function: " + function);

        return counter;
    }

    private bool HasGameExited()
    {
        try
        {
            return _game.HasExited;
        }
        // Restore the code when the check fails, because a disposed Process or a denied query doesn't mean that the game exited.
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
        {
            return false;
        }
    }
}
