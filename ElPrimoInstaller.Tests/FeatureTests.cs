using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using ElPrimoInstaller.Forms;
using ElPrimoInstaller.Resources;
using ElPrimoInstaller.Utility;
using Xunit;
using static ElPrimoInstaller.Resources.Resources;

namespace ElPrimoInstaller.Tests;

public sealed class FeatureTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "ElPrimoFeatureTests_" + Guid.NewGuid().ToString("N"));

    public FeatureTests()
    {
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }

    [Fact]
    public void Rebrand_MetadataAndEmbeddedResources_UseElPrimoInstallerIdentity()
    {
        Assert.Equal("ElPrimoInstaller", Program.Name);
        Assert.Equal("ElPrimoInstaller.exe", Program.RepositoryExecutable);
        Assert.Equal("ElPrimoInstaller.zip", Program.RepositoryPackage);
        Assert.Equal("ElPrimoInstaller-CI", Program.RepositoryPrereleasePrefix);

        HashSet<string> embedded = Resources.Resources.EmbeddedResources;
        Assert.Contains("CreamAPI.steam_api64.dll", embedded);
        Assert.Contains("SmokeAPI.steam_api64.dll", embedded);
        Assert.Contains("ScreamAPI.EOSSDK-Win64-Shipping.dll", embedded);
        Assert.Contains("UplayR1.uplay_r1_loader64.dll", embedded);
        Assert.Contains("UplayR2.upc_r2_loader64.dll", embedded);
    }

    [Fact]
    public void Resources_SHA256_MatchesExtractedResourceAndInvalidatesOnChange()
    {
        string manifestSha = "SmokeAPI.steam_api64.dll".GetManifestResourceSHA256();
        Assert.NotNull(manifestSha);
        Assert.Equal(64, manifestSha.Length);

        string extracted = Path.Combine(_tempDir, "steam_api64.dll");
        "SmokeAPI.steam_api64.dll".WriteManifestResource(extracted);
        Assert.Equal(manifestSha, extracted.ComputeSHA256());

        File.WriteAllText(extracted, "modified");
        Assert.Equal(manifestSha, extracted.ComputeSHA256()); // cached
        extracted.InvalidateMd5Cache();
        Assert.NotEqual(manifestSha, extracted.ComputeSHA256());
    }

    [Theory]
    [InlineData(AppLanguage.Spanish, "en-US", true)]
    [InlineData(AppLanguage.English, "es-ES", false)]
    [InlineData(AppLanguage.Auto, "es-ES", true)]
    [InlineData(AppLanguage.Auto, "es-MX", true)]
    [InlineData(AppLanguage.Auto, "en-US", false)]
    public void Localization_IsSpanishFor_ResolvesLanguageAndAutoCulture(AppLanguage lang, string cultureName, bool expectedSpanish)
    {
        Assert.Equal(expectedSpanish, L.IsSpanishFor(lang, new CultureInfo(cultureName)));
    }

    [Fact]
    public void Localization_Get_SwitchesLiveBetweenEnglishAndSpanish()
    {
        AppLanguage previous = Program.Language;
        try
        {
            Program.Language = AppLanguage.English;
            Assert.Equal("Settings", L.Get("Settings", "Ajustes"));

            Program.Language = AppLanguage.Spanish;
            Assert.Equal("Ajustes", L.Get("Settings", "Ajustes"));
        }
        finally
        {
            Program.Language = previous;
        }
    }

    [Fact]
    public void MainForm_MatchesSearchFilter_MatchesGameOrChildDlcByNameAndId()
    {
        string gameId = "test_search_" + Guid.NewGuid().ToString("N")[..8];
        Selection selection = Selection.GetOrCreate(
            Platform.Steam,
            gameId,
            "Cyber Adventure",
            _tempDir,
            [_tempDir],
            []);

        try
        {
            SelectionDLC dlc = SelectionDLC.GetOrCreate(DLCType.Steam, gameId, "778899", "Phantom Liberty Pack");
            dlc.Selection = selection;

            Assert.True(MainForm.MatchesSearchFilter(selection, "", out bool viaDlcEmpty));
            Assert.False(viaDlcEmpty);

            Assert.True(MainForm.MatchesSearchFilter(selection, "cyber", out bool viaDlcGame));
            Assert.False(viaDlcGame);

            Assert.True(MainForm.MatchesSearchFilter(selection, "phantom", out bool viaDlcName));
            Assert.True(viaDlcName);

            Assert.True(MainForm.MatchesSearchFilter(selection, "778899", out bool viaDlcId));
            Assert.True(viaDlcId);

            Assert.False(MainForm.MatchesSearchFilter(selection, "nonexistent_xyz", out _));
        }
        finally
        {
            selection.Remove();
        }
    }

    [Fact]
    public async Task CustomGameDetector_DetectsSteamEpicUbisoftAndRejectsEmptyFolder()
    {
        string emptyDir = Path.Combine(_tempDir, "EmptyFolder");
        Directory.CreateDirectory(emptyDir);
        Assert.Null(await CustomGameDetector.DetectAsync(emptyDir));

        // Steam folder with steam_api64.dll + steam_appid.txt
        string steamDir = Path.Combine(_tempDir, "PortableSteamGame");
        string steamBin = Path.Combine(steamDir, "bin");
        Directory.CreateDirectory(steamBin);
        "CreamAPI.steam_api64.dll".WriteManifestResource(Path.Combine(steamBin, "steam_api64.dll"));
        File.WriteAllText(Path.Combine(steamDir, "steam_appid.txt"), "480\n");

        DetectedCustomGame steamDetected = await CustomGameDetector.DetectAsync(steamDir);
        Assert.NotNull(steamDetected);
        Assert.Equal(Platform.Steam, steamDetected.Platform);
        Assert.Equal("480", steamDetected.Id);
        Assert.Equal("PortableSteamGame", steamDetected.Name);

        // Epic folder with EOSSDK-Win64-Shipping.dll
        string epicDir = Path.Combine(_tempDir, "PortableEpicGame");
        Directory.CreateDirectory(epicDir);
        "ScreamAPI.EOSSDK-Win64-Shipping.dll".WriteManifestResource(Path.Combine(epicDir, "EOSSDK-Win64-Shipping.dll"));

        DetectedCustomGame epicDetected = await CustomGameDetector.DetectAsync(epicDir);
        Assert.NotNull(epicDetected);
        Assert.Equal(Platform.Epic, epicDetected.Platform);
        Assert.StartsWith("custom_epic_", epicDetected.Id, StringComparison.Ordinal);

        // Ubisoft folder with upc_r2_loader64.dll
        string ubiDir = Path.Combine(_tempDir, "PortableUbiGame");
        Directory.CreateDirectory(ubiDir);
        "UplayR2.upc_r2_loader64.dll".WriteManifestResource(Path.Combine(ubiDir, "upc_r2_loader64.dll"));

        DetectedCustomGame ubiDetected = await CustomGameDetector.DetectAsync(ubiDir);
        Assert.NotNull(ubiDetected);
        Assert.Equal(Platform.Ubisoft, ubiDetected.Platform);
        Assert.StartsWith("custom_ubi_", ubiDetected.Id, StringComparison.Ordinal);
    }

    [Fact]
    public void CustomGameDetector_TryReadSteamAppId_FallsBackToCreamApiIni()
    {
        string iniDir = Path.Combine(_tempDir, "CreamIniGame");
        Directory.CreateDirectory(iniDir);
        File.WriteAllText(Path.Combine(iniDir, "cream_api.ini"), "[steam]\nappid = 620\n");

        Assert.Equal("620", CustomGameDetector.TryReadSteamAppId(iniDir));
    }

    [Fact]
    public void ProfileBackup_ExportAndParse_ValidatesSchemaAndRoundTripsSettings()
    {
        string exportedJson = ProgramData.ExportProfileJson();
        Assert.True(ProgramData.TryParseProfilePackage(exportedJson, out ProfilePackage pkg, out string err));
        Assert.Null(err);
        Assert.NotNull(pkg);
        Assert.Equal(1, pkg.SchemaVersion);
        Assert.StartsWith("ElPrimoInstaller", pkg.ExportedBy, StringComparison.Ordinal);
        Assert.NotNull(pkg.Settings);

        Assert.False(ProgramData.TryParseProfilePackage("", out _, out string emptyErr));
        Assert.NotNull(emptyErr);

        Assert.False(ProgramData.TryParseProfilePackage("{\"unrelated\":true}", out _, out string invalidErr));
        Assert.NotNull(invalidErr);
    }

    [Fact]
    public void Branding_CustomLogoIconMr32AuthorAndRomaniBadge_LoadAndRenderCleanly()
    {
        Assert.Equal("Mr32", Program.Author);
        Assert.Contains("by Mr32", Program.ApplicationName, StringComparison.Ordinal);

        using System.Drawing.Icon appIcon = Properties.Resources.Icon;
        Assert.NotNull(appIcon);
        Assert.True(appIcon.Width > 0);
        Assert.True(appIcon.Height > 0);

        using Components.RomaniBrandBadge badge = new();
        Assert.True(badge.Width >= 30);
        Assert.True(badge.Height >= 19);
        using System.Drawing.Bitmap surface = new(badge.Width, badge.Height);
        badge.DrawToBitmap(surface, new System.Drawing.Rectangle(0, 0, badge.Width, badge.Height));
    }

    [Fact]
    public void Diagnostics_CanLaunchAndValidateSteamGame_EnforcesPlatformRules()
    {
        Assert.False(Diagnostics.CanLaunchGame(null));
        Assert.False(Diagnostics.CanValidateSteamGame(null));

        Selection pl = Selection.GetOrCreate(Platform.Paradox, "PL", "Paradox Launcher", _tempDir, [_tempDir], []);
        Selection customSteam = Selection.GetOrCreate(Platform.Steam, "custom_steam_12345", "Custom Game", _tempDir, [_tempDir], []);
        Selection epic = Selection.GetOrCreate(Platform.Epic, "epic_ns", "Epic Game", _tempDir, [_tempDir], []);
        try
        {
            Assert.False(Diagnostics.CanLaunchGame(pl));
            Assert.False(Diagnostics.CanValidateSteamGame(pl));
            Assert.False(Diagnostics.CanValidateSteamGame(customSteam));
            Assert.False(Diagnostics.CanValidateSteamGame(epic));
        }
        finally
        {
            pl.Remove();
            customSteam.Remove();
            epic.Remove();
        }
    }

    [Fact]
    public void Antivirus_BuildBlockedDescription_LocalizesInSpanishAndEnglish()
    {
        AppLanguage previous = Program.Language;
        try
        {
            Program.Language = AppLanguage.Spanish;
            string esText = Antivirus.BuildBlockedDescription("Fallo al escribir", @"C:\Game\steam_api64.dll", @"C:\Game\steam_api64.dll", false, false);
            Assert.Contains("Windows Defender está activo", esText, StringComparison.Ordinal);

            Program.Language = AppLanguage.English;
            string enText = Antivirus.BuildBlockedDescription("Failed to write crucial file", @"C:\Game\steam_api64.dll", @"C:\Game\steam_api64.dll", false, false);
            Assert.Contains("Windows Defender is currently active", enText, StringComparison.Ordinal);
        }
        finally
        {
            Program.Language = previous;
        }
    }
}
