using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using ElPrimoUnlocker.Forms;
using ElPrimoUnlocker.Resources;
using ElPrimoUnlocker.Utility;
using Xunit;
using static ElPrimoUnlocker.Resources.Resources;

namespace ElPrimoUnlocker.Tests;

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
    public void Rebrand_MetadataAndEmbeddedResources_UseElPrimoUnlockerIdentity()
    {
        Assert.Equal("ElPrimoUnlocker", Program.Name);
        Assert.Equal("ElPrimoUnlocker.exe", Program.RepositoryExecutable);
        Assert.Equal("ElPrimoUnlocker.zip", Program.RepositoryPackage);
        Assert.Equal("ElPrimoUnlocker-CI", Program.RepositoryPrereleasePrefix);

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
        Assert.StartsWith("ElPrimoUnlocker", pkg.ExportedBy, StringComparison.Ordinal);
        Assert.NotNull(pkg.Settings);

        Assert.False(ProgramData.TryParseProfilePackage("", out _, out string emptyErr));
        Assert.NotNull(emptyErr);

        Assert.False(ProgramData.TryParseProfilePackage("{\"unrelated\":true}", out _, out string invalidErr));
        Assert.NotNull(invalidErr);
    }

    [Fact]
    public void Branding_CustomLogoIconMr32AuthorAndRomaniBadge_LoadAndRenderCleanly()
    {
        Assert.Equal("ElPrimoUnlocker", Program.Name);
        Assert.Equal("1.0.0", Program.Version);
        Assert.Equal("Mr32-Dev", Program.Author);
        Assert.Contains("ElPrimoUnlocker v1.0.0", Program.ApplicationName, StringComparison.Ordinal);
        Assert.Contains("(by Mr32-Dev): Automatic DLC Unlocker", Program.ApplicationName, StringComparison.Ordinal);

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

    [Fact]
    public async Task SteamPicsClient_ConvertKeyValueToCmdAppData_MapsCommonExtendedAndDepots()
    {
        SteamKit2.KeyValue root = new("appinfo");
        SteamKit2.KeyValue common = new("common");
        common.Children.Add(new SteamKit2.KeyValue("name", "Test Base Game"));
        common.Children.Add(new SteamKit2.KeyValue("type", "Game"));
        root.Children.Add(common);

        SteamKit2.KeyValue extended = new("extended");
        extended.Children.Add(new SteamKit2.KeyValue("listofdlc", "1001,1002"));
        root.Children.Add(extended);

        SteamKit2.KeyValue depots = new("depots");
        SteamKit2.KeyValue dlcDepot = new("1003");
        dlcDepot.Children.Add(new SteamKit2.KeyValue("dlcappid", "1003"));
        depots.Children.Add(dlcDepot);
        root.Children.Add(depots);

        Platforms.Steam.CmdAppData parsed = Platforms.Steam.SteamPicsClient.ConvertKeyValueToCmdAppData(root);
        Assert.NotNull(parsed);
        Assert.Equal("Test Base Game", parsed.Common?.Name);

        HashSet<string> dlcIds = await Platforms.Steam.SteamCMD.ParseDlcAppIds(parsed);
        Assert.Contains("1001", dlcIds);
        Assert.Contains("1002", dlcIds);
        Assert.Contains("1003", dlcIds);
    }

    [Fact]
    public void SteamDepotAnalyzer_EvaluatesIncludedInstalledMissingAndIgnoresNonWindowsDepots()
    {
        const string acf = """
            "AppState"
            {
                "appid" "500"
                "InstalledDepots"
                {
                    "501"
                    {
                        "manifest" "111222333"
                    }
                }
                "MountedDepots"
                {
                    "502" "444555666"
                }
            }
            """;

        HashSet<string> installed = Platforms.Steam.SteamDepotAnalyzer.ParseInstalledDepotsFromAcf(acf);
        Assert.Contains("501", installed);
        Assert.Contains("502", installed);

        const string baseCmdJson = """
            {
              "common": { "name": "BaseGame", "type": "Game" },
              "depots": {
                "501": {
                  "dlcappid": "9001",
                  "manifests": { "public": { "gid": "111" } }
                },
                "503": {
                  "dlcappid": "9002",
                  "manifests": { "public": { "gid": "222" } }
                },
                "504": {
                  "dlcappid": "9003",
                  "config": { "oslist": "macos" },
                  "manifests": { "public": { "gid": "333" } }
                }
              }
            }
            """;

        Platforms.Steam.CmdAppData baseData =
            Newtonsoft.Json.JsonConvert.DeserializeObject<Platforms.Steam.CmdAppData>(baseCmdJson);

        // DLC 9000 has no separate depot -> IncludedInBaseGame
        Assert.Equal(
            Platforms.Steam.DlcDepotState.IncludedInBaseGame,
            Platforms.Steam.SteamDepotAnalyzer.EvaluateDlcDepotState("9000", baseData, null, installed));

        // DLC 9001 has Windows depot 501 which IS installed -> SeparateDepotInstalled
        Assert.Equal(
            Platforms.Steam.DlcDepotState.SeparateDepotInstalled,
            Platforms.Steam.SteamDepotAnalyzer.EvaluateDlcDepotState("9001", baseData, null, installed));

        // DLC 9002 has Windows depot 503 which is NOT installed -> SeparateFilesMissing
        Assert.Equal(
            Platforms.Steam.DlcDepotState.SeparateFilesMissing,
            Platforms.Steam.SteamDepotAnalyzer.EvaluateDlcDepotState("9002", baseData, null, installed));

        // DLC 9003 only has a macOS depot -> IncludedInBaseGame on Windows (no false warning)
        Assert.Equal(
            Platforms.Steam.DlcDepotState.IncludedInBaseGame,
            Platforms.Steam.SteamDepotAnalyzer.EvaluateDlcDepotState("9003", baseData, null, installed));

        SelectionDLC dlc = SelectionDLC.GetOrCreate(DLCType.Steam, "500", "9002", "Expansion Map");
        dlc.DepotState = Platforms.Steam.DlcDepotState.SeparateFilesMissing;
        Assert.False(string.IsNullOrWhiteSpace(dlc.TreeNode.ToolTipText));
        dlc.Selection = null;
        _ = SelectionDLC.All.TryRemove(dlc, out _);
    }

    [Fact]
    public void CacheInvalidation_ClearsPicsCooldownAndHttpCachesCleanly()
    {
        Platforms.Steam.SteamPicsClient.InvalidateApp("480");
        Platforms.Steam.SteamPicsClient.ClearCache();
        ProgramData.InvalidateCooldown("480");
        ProgramData.ClearCooldownCache();
        HttpClientManager.ClearCache();
    }

    [Fact]
    public void ResourceOverrides_ValidPeOverrideReplacesBundledDllAndIsRecognizedAsResource()
    {
        IReadOnlyList<string> previousRoots = Resources.Resources.OverrideSearchRoots;
        try
        {
            string overrideRoot = Path.Combine(_tempDir, "overrides");
            string smokeDir = Path.Combine(overrideRoot, "SmokeAPI");
            string koaDir = Path.Combine(overrideRoot, "Koaloader", "version-64");
            Directory.CreateDirectory(smokeDir);
            Directory.CreateDirectory(koaDir);

            // Corrupt/non-PE override must be rejected safely and fall back to embedded resource
            string badOverride = Path.Combine(smokeDir, "steam_api64.dll");
            File.WriteAllText(badOverride, "not a valid pe dll");
            Resources.Resources.OverrideSearchRoots = [overrideRoot];
            Assert.Null(Resources.Resources.ResolveOverrideFile("SmokeAPI.steam_api64.dll"));

            // Valid PE header override (MZ + >=64 bytes) must be selected, written, and recognized by IsResourceFile
            byte[] fakePe = new byte[128];
            fakePe[0] = (byte)'M';
            fakePe[1] = (byte)'Z';
            fakePe[64] = 0x42;
            File.WriteAllBytes(badOverride, fakePe);

            Assert.Equal(badOverride, Resources.Resources.ResolveOverrideFile("SmokeAPI.steam_api64.dll"));

            string deployed = Path.Combine(_tempDir, "deployed_steam_api64.dll");
            "SmokeAPI.steam_api64.dll".WriteManifestResource(deployed);
            Assert.Equal(fakePe, File.ReadAllBytes(deployed));
            Assert.True(deployed.MatchesManifestResource("SmokeAPI.steam_api64.dll"));
            Assert.True(deployed.IsResourceFile(ResourceIdentifier.Steamworks64));
            Assert.True(deployed.IsResourceFile());

            // Koaloader dashed folder mapping (Koaloader.version_64.version.dll -> Koaloader\version-64\version.dll)
            string koaOverride = Path.Combine(koaDir, "version.dll");
            File.WriteAllBytes(koaOverride, fakePe);
            Assert.Equal(koaOverride, Resources.Resources.ResolveOverrideFile("Koaloader.version_64.version.dll"));
        }
        finally
        {
            Resources.Resources.OverrideSearchRoots = previousRoots;
        }
    }

    [Fact]
    public void SteamPicsClient_CircuitBreaker_OpensAfterRepeatedFailuresAndResetsOnClearCache()
    {
        Platforms.Steam.SteamPicsClient.ResetCircuitBreaker();
        try
        {
            Assert.False(Platforms.Steam.SteamPicsClient.IsCircuitOpen);
            Platforms.Steam.SteamPicsClient.RecordFailureForCircuitBreaker("test failure 1");
            Assert.False(Platforms.Steam.SteamPicsClient.IsCircuitOpen);
            Platforms.Steam.SteamPicsClient.RecordFailureForCircuitBreaker("test failure 2");
            Assert.True(Platforms.Steam.SteamPicsClient.IsCircuitOpen);

            Platforms.Steam.SteamPicsClient.ClearCache();
            Assert.False(Platforms.Steam.SteamPicsClient.IsCircuitOpen);
        }
        finally
        {
            Platforms.Steam.SteamPicsClient.ResetCircuitBreaker();
        }
    }

    [Fact]
    public void MissingFilesLabelAndTooltip_AreClearInSpanishAndEnglish()
    {
        AppLanguage previous = Program.Language;
        try
        {
            Program.Language = AppLanguage.Spanish;
            Assert.Contains("Sin archivos del DLC", SelectionDLC.GetMissingFilesTag(), StringComparison.Ordinal);
            Assert.Contains("Instalar manualmente", SelectionDLC.GetMissingFilesTag(), StringComparison.Ordinal);
            Assert.Contains("no descarga archivos de DLC", SelectionDLC.GetMissingFilesTooltip(), StringComparison.Ordinal);

            Program.Language = AppLanguage.English;
            Assert.Contains("Missing DLC files", SelectionDLC.GetMissingFilesTag(), StringComparison.Ordinal);
            Assert.Contains("does not download DLC files", SelectionDLC.GetMissingFilesTooltip(), StringComparison.Ordinal);
        }
        finally
        {
            Program.Language = previous;
        }
    }
}
