using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ElPrimoInstaller.Utility;
using Gameloop.Vdf.Linq;
using Newtonsoft.Json.Linq;

namespace ElPrimoInstaller.Platforms.Steam;

internal enum DlcDepotState
{
    Unknown = 0,
    IncludedInBaseGame = 1,
    SeparateDepotInstalled = 2,
    SeparateFilesMissing = 3
}

/// <summary>
/// Analyzes Steam PICS AppInfo depot metadata and local .acf manifests to detect whether a DLC
/// ships inside the base game or requires its own separate depot files that are missing locally.
/// </summary>
internal static class SteamDepotAnalyzer
{
    internal static HashSet<string> ParseInstalledDepotsFromAcf(string acfContent)
    {
        HashSet<string> installed = new(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(acfContent) || !ValveDataFile.TryDeserialize(acfContent, out VProperty root))
            return installed;

        CollectDepotKeys(root.Value.GetChild("InstalledDepots"), installed);
        CollectDepotKeys(root.Value.GetChild("MountedDepots"), installed);
        return installed;
    }

    private static void CollectDepotKeys(VToken section, HashSet<string> target)
    {
        if (section is not VObject obj)
            return;

        foreach (VProperty prop in obj.Children().OfType<VProperty>())
            if (uint.TryParse(prop.Key, out uint id) && id > 0)
                _ = target.Add(prop.Key);
    }

    internal static HashSet<string> TryReadInstalledDepotsForGame(string gameAppId, string gameDirectory)
    {
        if (string.IsNullOrWhiteSpace(gameAppId) || string.IsNullOrWhiteSpace(gameDirectory))
            return null;

        try
        {
            DirectoryInfo commonDir = Directory.GetParent(gameDirectory);
            DirectoryInfo steamAppsDir = commonDir?.Name.Equals("common", StringComparison.OrdinalIgnoreCase) == true
                ? commonDir.Parent
                : null;

            if (steamAppsDir is not null)
            {
                string acfPath = Path.Combine(steamAppsDir.FullName, $"appmanifest_{gameAppId}.acf");
                if (acfPath.FileExists())
                    return ParseInstalledDepotsFromAcf(acfPath.ReadFile());
            }
        }
        catch
        {
            // ignored
        }

        return null;
    }

    internal static HashSet<string> GetRequiredWindowsDepotsForDlc(
        string dlcAppId,
        CmdAppData baseGameData,
        CmdAppData dlcData = null)
    {
        HashSet<string> requiredDepots = new(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(dlcAppId))
            return requiredDepots;

        if (baseGameData?.Depots is not null)
        {
            foreach ((string key, dynamic rawDepot) in baseGameData.Depots)
            {
                if (!uint.TryParse(key, out uint _) || rawDepot is not JObject depotObj)
                    continue;

                string depotDlcAppId = depotObj["dlcappid"]?.ToString();
                if (!string.Equals(depotDlcAppId, dlcAppId, StringComparison.Ordinal) &&
                    !string.Equals(key, dlcAppId, StringComparison.Ordinal))
                    continue;

                if (IsDownloadableWindowsFileDepot(depotObj))
                    _ = requiredDepots.Add(key);
            }
        }

        if (dlcData?.Depots is not null)
        {
            foreach ((string key, dynamic rawDepot) in dlcData.Depots)
            {
                if (!uint.TryParse(key, out uint _) || rawDepot is not JObject depotObj)
                    continue;

                string depotDlcAppId = depotObj["dlcappid"]?.ToString();
                if (!string.IsNullOrEmpty(depotDlcAppId) &&
                    !string.Equals(depotDlcAppId, dlcAppId, StringComparison.Ordinal))
                    continue;

                if (IsDownloadableWindowsFileDepot(depotObj))
                    _ = requiredDepots.Add(key);
            }
        }

        return requiredDepots;
    }

    private static bool IsDownloadableWindowsFileDepot(JObject depotObj)
    {
        if (depotObj["sharedinstall"]?.ToString() == "1")
            return false;

        if (depotObj["depotfromapp"] is not null)
            return false;

        string osList = depotObj["config"]?["oslist"]?.ToString();
        if (!string.IsNullOrWhiteSpace(osList) &&
            !osList.Contains("windows", StringComparison.OrdinalIgnoreCase))
            return false;

        if (depotObj["manifests"] is JObject manifests && manifests.HasValues)
            return true;

        string maxSizeRaw = depotObj["maxsize"]?.ToString();
        return long.TryParse(maxSizeRaw, out long maxSize) && maxSize > 0;
    }

    internal static DlcDepotState EvaluateDlcDepotState(
        string dlcAppId,
        CmdAppData baseGameData,
        CmdAppData dlcData = null,
        HashSet<string> installedDepots = null)
    {
        if (baseGameData is null && dlcData is null)
            return DlcDepotState.Unknown;

        HashSet<string> requiredDepots = GetRequiredWindowsDepotsForDlc(dlcAppId, baseGameData, dlcData);
        if (requiredDepots.Count == 0)
            return DlcDepotState.IncludedInBaseGame;

        if (installedDepots is not null && requiredDepots.Any(installedDepots.Contains))
            return DlcDepotState.SeparateDepotInstalled;

        return DlcDepotState.SeparateFilesMissing;
    }
}
