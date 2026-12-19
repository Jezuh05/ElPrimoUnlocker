using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading;
using ElPrimoInstaller.Platforms.Steam;
using ElPrimoInstaller.Resources;
using ElPrimoInstaller.Utility;
using Gameloop.Vdf.Linq;
using Xunit;

namespace ElPrimoInstaller.Tests;

public sealed class ExtendedTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ElPrimoInstallerExtTests_" + Guid.NewGuid().ToString("N"));

    public ExtendedTests()
    {
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }

    [Theory]
    [InlineData("v5.2.0.0", "5.2.0.0")]
    [InlineData("V5.2.1", "5.2.1")]
    [InlineData("5.0.0", "5.0.0")]
    public void ProgramRelease_Version_ParsesValidTags(string tag, string expected)
    {
        ProgramRelease release = new() { TagName = tag };
        Assert.Equal(Version.Parse(expected), release.Version);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ci-rolling")]
    public void ProgramRelease_Version_ReturnsNullForNonVersionTags(string tag)
    {
        ProgramRelease release = new() { TagName = tag };
        Assert.Null(release.Version);
    }

    [Fact]
    public void ProgramRelease_Changes_HandlesLfAndCrlfWithoutCorruptingInnerHyphens()
    {
        ProgramRelease release = new()
        {
            Body = "- SmokeAPI - Fixed quotes in DLC names\n* Koaloader - Improved 32-bit/64-bit detection\r\n\r\nPlain note line"
        };

        Assert.Equal(
            [
                "SmokeAPI - Fixed quotes in DLC names",
                "Koaloader - Improved 32-bit/64-bit detection",
                "Plain note line"
            ],
            release.Changes);
    }

    [Fact]
    public void ProgramRelease_CommitHash_ExtractsFromPrereleaseAsset()
    {
        ProgramRelease prerelease = new() { Prerelease = true };
        prerelease.Assets.Add(new Asset
        {
            Name = "ElPrimoInstaller-CI412-bcd29f4.exe",
            Size = 65_000_000L
        });

        Assert.Equal("bcd29f4", prerelease.CommitHash);
    }

    [Theory]
    [InlineData("5.2.0.0-CI412-bcd29f4", "bcd29f4")]
    [InlineData("5.2.0.0+5c9f5143939727f406359840c74e0f182f547e31", "5c9f5143939727f406359840c74e0f182f547e31")]
    [InlineData("5.2.0.0", null)]
    public void Program_ParseCommitHash_ExtractsExpectedSha(string productVersion, string expected)
    {
        Assert.Equal(expected, Program.ParseCommitHash(productVersion));
    }

    [Fact]
    public void Program_IsGameBlocked_DetectsProtectedNamesAndAntiCheatFolders()
    {
        bool previousSetting = Program.BlockProtectedGames;
        try
        {
            Program.BlockProtectedGames = true;
            Assert.True(Program.IsGameBlocked("PAYDAY 2"));

            string eacGameDir = Path.Combine(_tempDir, "SomeGame");
            Directory.CreateDirectory(Path.Combine(eacGameDir, "EasyAntiCheat"));
            Assert.True(Program.IsGameBlocked("SomeGame", eacGameDir));

            string cleanGameDir = Path.Combine(_tempDir, "CleanGame");
            Directory.CreateDirectory(cleanGameDir);
            Assert.False(Program.IsGameBlocked("CleanGame", cleanGameDir));

            Program.BlockProtectedGames = false;
            Assert.False(Program.IsGameBlocked("PAYDAY 2"));
            Assert.False(Program.IsGameBlocked("SomeGame", eacGameDir));
        }
        finally
        {
            Program.BlockProtectedGames = previousSetting;
        }
    }

    [Fact]
    public void ProgramData_TryParseCooldownUtc_WorksUnderSpanishLocaleForIsoAndLegacyFormats()
    {
        CultureInfo previousCulture = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new CultureInfo("es-ES");

            Assert.True(ProgramData.TryParseCooldownUtc("2026-12-18T18:55:00.0000000Z", out DateTime isoUtc));
            Assert.Equal(DateTimeKind.Utc, isoUtc.Kind);
            Assert.Equal(new DateTime(2026, 12, 18, 18, 55, 0, DateTimeKind.Utc), isoUtc);

            // Legacy invariant format MM/dd/yyyy on day > 12 previously failed under es-ES
            Assert.True(ProgramData.TryParseCooldownUtc("12/18/2026 18:55:00", out DateTime legacyUtc));
            Assert.Equal(new DateTime(2026, 12, 18, 18, 55, 0, DateTimeKind.Utc), legacyUtc);
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = previousCulture;
        }
    }

    [Fact]
    public void SafeIO_WriteFileAtomic_OverwritesCleanlyAndLeavesNoTempFiles()
    {
        string target = Path.Combine(_tempDir, "settings.json");
        target.WriteFileAtomic("{\"v\":1}");
        Assert.Equal("{\"v\":1}", File.ReadAllText(target));

        target.WriteFileAtomic("{\"v\":2}");
        Assert.Equal("{\"v\":2}", File.ReadAllText(target));
        Assert.Empty(Directory.GetFiles(_tempDir, "*.tmp"));
    }

    [Fact]
    public void SmokeAPI_ReadConfigDlcIds_ParsesOverridesExtraDlcsAndDefaultStatus()
    {
        string configPath = Path.Combine(_tempDir, "SmokeAPI.config.json");
        File.WriteAllText(configPath, """
            {
              "default_app_status": "locked",
              "override_dlc_status": {
                "101": "unlocked",
                "102": "locked",
                "103": "original"
              },
              "extra_dlcs": {
                "999": {
                  "dlcs": {
                    "201": "Hidden Expansion"
                  }
                }
              }
            }
            """);

        (HashSet<string> enabled, HashSet<string> disabled, string defaultStatus) =
            SmokeAPI.ReadConfigDlcIds(_tempDir);

        Assert.Equal("locked", defaultStatus);
        Assert.Contains("101", enabled);
        Assert.Contains("201", enabled);
        Assert.Contains("102", disabled);
        Assert.DoesNotContain("103", enabled);
        Assert.DoesNotContain("103", disabled);
    }

    [Fact]
    public void SmokeAPI_ReadConfigDlcIds_ReturnsNullTupleOnInvalidJson()
    {
        string configPath = Path.Combine(_tempDir, "SmokeAPI.config.json");
        File.WriteAllText(configPath, "{ invalid json");

        (HashSet<string> enabled, HashSet<string> disabled, string defaultStatus) =
            SmokeAPI.ReadConfigDlcIds(_tempDir);

        Assert.Null(enabled);
        Assert.Null(disabled);
        Assert.Null(defaultStatus);
    }

    [Fact]
    public void PeImports_TryGetImportedModules_Reads32And64BitPeAndRejectsTextFiles()
    {
        string dll64 = Path.Combine(_tempDir, "steam_api64.dll");
        string dll32 = Path.Combine(_tempDir, "steam_api.dll");
        string notPe = Path.Combine(_tempDir, "readme.txt");

        "CreamAPI.steam_api64.dll".WriteManifestResource(dll64);
        "CreamAPI.steam_api.dll".WriteManifestResource(dll32);
        File.WriteAllText(notPe, "not a PE image");

        Assert.True(PeImports.TryGetImportedModules(dll64, out HashSet<string> modules64));
        Assert.Contains("kernel32.dll", modules64);

        Assert.True(PeImports.TryGetImportedModules(dll32, out HashSet<string> modules32));
        Assert.Contains("kernel32.dll", modules32);

        Assert.False(PeImports.TryGetImportedModules(notPe, out _));
    }

    [Fact]
    public void IconGrabber_ToIcon_CreatesValidOwnedIconWithoutLeaking()
    {
        using Bitmap bmp = new(16, 16);
        using Icon icon = bmp.ToIcon();
        Assert.Equal(16, icon.Width);
        Assert.Equal(16, icon.Height);
    }

    [Fact]
    public void Antivirus_IsBlocked_DetectsWin32VirusCodesAndMessages()
    {
        IOException infected = new("Blocked", unchecked((int)0x800700E1)); // 225 = ERROR_VIRUS_INFECTED
        IOException deleted = new("Blocked", unchecked((int)0x800700E2));  // 226 = ERROR_VIRUS_DELETED
        IOException messageMatch = new("Operation did not complete successfully because the file contains a virus or potentially unwanted software.");
        IOException normalIo = new("The process cannot access the file because it is being used by another process.");

        Assert.True(Antivirus.IsBlocked(infected));
        Assert.True(Antivirus.IsBlocked(deleted));
        Assert.True(Antivirus.IsBlocked(messageMatch));
        Assert.False(Antivirus.IsBlocked(normalIo));
        Assert.False(Antivirus.IsBlocked(null));
    }

    [Fact]
    public void ValveDataFile_TryDeserialize_ParsesValidVdfAndRejectsMalformed()
    {
        const string validVdf = """
            "AppState"
            {
                "appid"     "480"
                "name"      "Spacewar"
            }
            """;

        Assert.True(ValveDataFile.TryDeserialize(validVdf, out VProperty prop));
        Assert.Equal("480", prop.Value.GetChild("appid")?.ToString());

        Assert.False(ValveDataFile.TryDeserialize("\"unterminated {", out _));
    }
}
