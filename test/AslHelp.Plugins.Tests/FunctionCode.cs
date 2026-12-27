namespace AslHelp.Plugins.Tests;

/// <summary>
///     Provides the code of the function that the test processes run and the plugin patches.
/// </summary>
internal static class FunctionCode
{
    /// <summary>
    ///     Gets the code, which returns 42 in a 32-bit and a 64-bit process.
    /// </summary>
    public static byte[] Bytes { get; } =
    [
        0x53,                         // push rbx
        0xBB, 0x2A, 0x00, 0x00, 0x00, // mov ebx, 42
        0x89, 0xD8,                   // mov eax, ebx
        0x5B,                         // pop rbx
        0xC3,                         // ret
    ];
}
