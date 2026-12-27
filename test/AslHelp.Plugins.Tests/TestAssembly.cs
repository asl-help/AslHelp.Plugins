using Microsoft.CSharp;
using NUnit.Framework;
using System.CodeDom.Compiler;
using System.Linq;

namespace AslHelp.Plugins.Tests;

/// <summary>
///     Provides the assemblies a test compiles while it runs.
/// </summary>
internal static class TestAssembly
{
    /// <summary>
    ///     Compiles an assembly with the compiler of .NET Framework and fails the test when the source has errors.
    /// </summary>
    /// <param name="parameters">The references, the path and the kind of the assembly.</param>
    /// <param name="source">The C# source.</param>
    /// <returns>
    ///     The path of the assembly.
    /// </returns>
    public static string Compile(CompilerParameters parameters, string source)
    {
        using CSharpCodeProvider provider = new();

        var results = provider.CompileAssemblyFromSource(parameters, source);
        Assert.That(results.Errors.HasErrors, Is.False, () => string.Join("\n", results.Errors.Cast<CompilerError>()));

        return parameters.OutputAssembly;
    }
}
