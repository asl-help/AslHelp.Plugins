using AslHelp.Memory;
using AslHelp.Memory.Watching;

namespace AslHelp.Plugins.Tests;

/// <summary>
///     Provides a watcher that counts its reads and reads a value that a test sets by hand.
/// </summary>
/// <typeparam name="T">The type of the value.</typeparam>
/// <param name="ticks">The tick counter that limits the watcher to 1 read per tick.</param>
internal sealed class FakeWatcher<T>(ITickCounter ticks) : Watcher<T>(ticks, new BufferMemory(Address.Zero, [], MemoryLayout.X64))
{
    /// <summary>
    ///     Gets or sets the error the reads fail with or <see langword="null"/> for reads that work.
    /// </summary>
    public ResultError? ReadError { get; set; }

    /// <summary>
    ///     Gets the number of reads.
    /// </summary>
    public int Reads { get; private set; }

    /// <summary>
    ///     Gets or sets the value the next read returns.
    /// </summary>
    public T? Value { get; set; }

    /// <inheritdoc/>
    protected override Result<T> Read(IMemoryReader reader)
    {
        Reads++;

        return ReadError is { } error ? Result.Err<T>(error) : Result.Ok(Value!);
    }
}
