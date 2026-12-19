using System;
using System.Collections.Generic;
using System.IO;
using ElPrimoInstaller.Resources;
using ElPrimoInstaller.Utility;
using Xunit;

namespace ElPrimoInstaller.Tests;

public sealed class CoreTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ElPrimoInstallerTests_" + Guid.NewGuid().ToString("N"));

    public CoreTests()
    {
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }

    [Fact]
    public void ReadConfigDlcs_ParsesDlcSectionAndStopsAtNextSection()
    {
        string configPath = Path.Combine(_tempDir, "cream_api.ini");
        File.WriteAllText(configPath, """
            [steam]
            appid = 12345

            [dlc]
            1001 = Expansion Pack
            1002 = Soundtrack = Deluxe Edition

            [steam_wrapper]
            9999 = ShouldNotBeRead
            """);

        List<(string id, string name)> dlcs = CreamAPI.ReadConfigDlcs(_tempDir);

        Assert.NotNull(dlcs);
        Assert.Equal(2, dlcs.Count);
        Assert.Equal(("1001", "Expansion Pack"), dlcs[0]);
        Assert.Equal(("1002", "Soundtrack = Deluxe Edition"), dlcs[1]);
    }

    [Fact]
    public void ReadConfigDlcs_ReturnsNullWhenFileDoesNotExist()
    {
        string missingDir = Path.Combine(_tempDir, "missing");
        Assert.Null(CreamAPI.ReadConfigDlcs(missingDir));
    }

    [Fact]
    public void SafeIO_EnumerateDirectory_ReturnsEmptyForMissingDirectory()
    {
        string missingDir = Path.Combine(_tempDir, "does_not_exist");
        Assert.Empty(missingDir.EnumerateDirectory("*.dll"));
        Assert.Empty(missingDir.EnumerateSubdirectories("*"));
    }

    [Fact]
    public void SafeIO_EnumerateDirectory_ReturnsMatchingFiles()
    {
        string fileA = Path.Combine(_tempDir, "a.txt");
        string fileB = Path.Combine(_tempDir, "b.log");
        File.WriteAllText(fileA, "a");
        File.WriteAllText(fileB, "b");

        IEnumerable<string> results = _tempDir.EnumerateDirectory("*.txt");
        Assert.Single(results, fileA);
    }

    [Fact]
    public void Resources_GetManifestResourceMD5_CachesAndReturnsUppercaseHex()
    {
        string md5First = "CreamAPI.steam_api64.dll".GetManifestResourceMD5();
        string md5Second = "CreamAPI.steam_api64.dll".GetManifestResourceMD5();

        Assert.NotNull(md5First);
        Assert.Equal(32, md5First.Length);
        Assert.Equal(md5First, md5Second);
        Assert.Equal(md5First.ToUpperInvariant(), md5First);
    }

    [Fact]
    public void Resources_ComputeMD5_AndInvalidateCache_ReflectsFileChanges()
    {
        string filePath = Path.Combine(_tempDir, "sample.bin");
        File.WriteAllText(filePath, "version-1");
        string hash1 = filePath.ComputeMD5();

        File.WriteAllText(filePath, "version-2");
        Assert.Equal(hash1, filePath.ComputeMD5()); // cached

        filePath.InvalidateMd5Cache();
        string hash2 = filePath.ComputeMD5();
        Assert.NotEqual(hash1, hash2);
    }

    [Fact]
    public void Diagnostics_GetNotepadPath_ReturnsExistingExecutable()
    {
        string notepadPath = Diagnostics.GetNotepadPath();
        Assert.False(string.IsNullOrWhiteSpace(notepadPath));
        Assert.True(File.Exists(notepadPath));
    }
}
