using AslHelp.Memory;
using AslHelp.Memory.Remote;

namespace AslHelp.Plugins.Tests.Sample;

/// <summary>
///     Attaches the made-up engine to any game process, with the objects of <see cref="SampleObject.CreateWorld"/>.
/// </summary>
internal sealed class SampleEngine : IEngine<SampleSurface>
{
    /// <inheritdoc/>
    public Result<SampleSurface> Attach(RemoteProcessMemory memory, MemoryModule mainModule)
    {
        return new SampleSurface(SampleObject.CreateWorld());
    }
}
