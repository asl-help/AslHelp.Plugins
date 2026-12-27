using System;

namespace AslHelp.Plugins.Tests;

/// <summary>
///     Reads how much the app domain allocated. A test turns on <see cref="AppDomain.MonitoringIsEnabled"/> first.
/// </summary>
internal static class AllocationMonitor
{
    /// <summary>
    ///     Collects the garbage and reads the total size of all allocations so far.
    /// </summary>
    /// <returns>
    ///     The size in bytes.
    /// </returns>
    public static long ReadBytes()
    {
        // Collect first, because the monitor only adds the allocations of a thread to the total at a collection.
        GC.Collect();

        return AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
    }
}
