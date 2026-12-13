using AslHelp.Memory;
using NUnit.Framework;
using System.IO;

namespace AslHelp.Plugins.Tests;

public sealed class PluginModuleTests
{
    // SHA-256 of the 3 bytes "abc".
    private const string AbcHash = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";

    // Windows doesn't return the path of every module, so the hash fails with the name instead of throwing.
    [Test]
    public void FileHash_WithoutAPath_FailsWithTheName()
    {
        PluginModule module = new(new MemoryModule("game.exe", null, new(new Address(0x1000), 0x100)));

        var hash = module.FileHash;

        Assert.That(hash.IsErr && hash.Error.Message == SR.FormatModuleFilePathUnknown("game.exe"), Is.True);
    }

    // A file that is gone fails with its path, so the script author sees which file to check.
    [Test]
    public void FileHash_OfAMissingFile_FailsWithThePath()
    {
        string path = Path.Combine(Path.GetTempPath(), "AslHelp.Plugins.Tests", "missing.exe");
        PluginModule module = new(new MemoryModule("missing.exe", path, new(new Address(0x1000), 0x100)));

        var hash = module.FileHash;

        Assert.That(hash.IsErr && hash.Error.Message.Contains(path), Is.True);
    }

    // The hash is SHA-256 in lowercase hex, which the hash option of a version takes.
    [Test]
    public void FileHash_OfAFile_IsItsSha256InLowercaseHex()
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "abc");
            PluginModule module = new(new MemoryModule("game.exe", path, new(new Address(0x1000), 0x100)));

            Assert.That(
                module.FileHash.TryUnwrap(out string? hash, out _) ? hash : null,
                Is.EqualTo(AbcHash));
        }
        finally
        {
            File.Delete(path);
        }
    }
    // A hash that worked stays, so a game that patches its file while it runs keeps the version it started with.
    [Test]
    public void FileHash_AfterTheFileChanged_KeepsTheFirstHash()
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "abc");
            PluginModule module = new(new MemoryModule("game.exe", path, new(new Address(0x1000), 0x100)));
            _ = module.FileHash;

            File.WriteAllText(path, "changed");

            Assert.That(module.FileHash.TryUnwrap(out string? hash, out _) ? hash : null, Is.EqualTo(AbcHash));
        }
        finally
        {
            File.Delete(path);
        }
    }

    // A failure doesn't stay, so the next use reads the file again.
    [Test]
    public void FileHash_AfterAFailure_HashesOnceTheFileExists()
    {
        string path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        PluginModule module = new(new MemoryModule("game.exe", path, new(new Address(0x1000), 0x100)));
        _ = module.FileHash;
        try
        {
            File.WriteAllText(path, "abc");

            Assert.That(module.FileHash.TryUnwrap(out string? hash, out _) ? hash : null, Is.EqualTo(AbcHash));
        }
        finally
        {
            File.Delete(path);
        }
    }

    // A running game keeps its own file open, so the hash reads a file that another handle writes.
    [Test]
    public void FileHash_OfAFileOpenForWriting_StillHashes()
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "abc");
            using FileStream writer = new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
            PluginModule module = new(new MemoryModule("game.exe", path, new(new Address(0x1000), 0x100)));

            Assert.That(module.FileHash.TryUnwrap(out string? hash, out _) ? hash : null, Is.EqualTo(AbcHash));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
