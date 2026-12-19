using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using ElPrimoInstaller.Components;
using ElPrimoInstaller.Platforms.Epic;
using ElPrimoInstaller.Platforms.Epic.Heroic;
using ElPrimoInstaller.Platforms.Paradox;
using ElPrimoInstaller.Platforms.Steam;
using ElPrimoInstaller.Platforms.Ubisoft;
using ElPrimoInstaller.Resources;
using ElPrimoInstaller.Utility;
using static ElPrimoInstaller.Resources.Resources;

namespace ElPrimoInstaller.Forms;

internal sealed partial class MainForm : CustomForm
{
    private async Task LoadSavedInstalledGames()
    {
        List<InstalledGameRecord> saved = ProgramData.ReadInstalledGames();
        if (saved.Count == 0)
            return;

        List<InstalledGameRecord> toRemove = [];
        foreach (InstalledGameRecord record in saved)
        {
            // Already in the list from this scan; ensure unlocker, proxy, and extra protection are set
            Selection existing = Selection.FromId(record.Platform, record.Id);
            if (existing is not null)
            {
                if (existing.InstalledUnlocker == InstalledUnlocker.None)
                    existing.InstalledUnlocker = record.Unlocker;
                // The saved record is the per-game proxy preference; games that need proxying because their
                // Steam API DLL is missing always keep it enabled.
                if (existing.SteamApiDllMissing)
                    existing.UseProxy = true;
                else
                {
                    existing.UseProxy = record.UseProxy;
                    existing.Proxy = record.UseProxy ? record.ProxyDllName : null;
                    existing.ProxyKind = record.UseProxy ? record.ProxyKind : ProxyKind.Native;
                }
                existing.ProxyExplicitlySet = true;
                if (record.UseExtraProtection)
                    existing.UseExtraProtection = true;
                continue;
            }

            // Root directory no longer exists mark for removal
            if (!record.RootDirectory.DirectoryExists())
            {
                toRemove.Add(record);
                continue;
            }

            // Reconstruct a minimal Selection from the saved record
            HashSet<string> dllDirectories =
                await record.RootDirectory.GetDllDirectoriesFromGameDirectory(record.Platform);
            if (dllDirectories is null || dllDirectories.Count == 0)
            {
                toRemove.Add(record);
                continue;
            }

            List<(string directory, BinaryType binaryType)> executableDirectories =
                await record.RootDirectory.GetExecutableDirectories(true);

            Selection selection = Selection.FromId(record.Platform, record.Id) ?? Selection.GetOrCreate(record.Platform, record.Id, record.Name,
                record.RootDirectory, dllDirectories, executableDirectories);
            selection.InstalledUnlocker = selection.DetectInstalledUnlocker();
            if (selection.InstalledUnlocker == InstalledUnlocker.None)
                selection.InstalledUnlocker = record.Unlocker;
            if (selection.InstalledUnlocker != InstalledUnlocker.None)
            {
                (string name, ProxyKind kind)? detectedProxy = selection.DetectInstalledProxy();
                if (detectedProxy is { } proxy)
                {
                    selection.UseProxy = true;
                    selection.Proxy = proxy.name;
                    selection.ProxyKind = proxy.kind;
                }
                else
                {
                    selection.UseProxy = record.UseProxy;
                    selection.Proxy = record.UseProxy ? record.ProxyDllName : null;
                    selection.ProxyKind = record.UseProxy ? record.ProxyKind : ProxyKind.Native;
                }
                selection.ProxyExplicitlySet = true;
            }
            selection.UseExtraProtection = record.UseExtraProtection;

            Invoke(delegate
            {
                if (selection.TreeNode.TreeView is null)
                    AddSelectionNode(selection);

                // Restore DLC children from saved record
                if (record.Dlc != null && record.Dlc.Count > 0)
                {
                    foreach (InstalledDlcRecord dlcRecord in record.Dlc)
                    {
                        if (!Enum.TryParse(dlcRecord.DlcType, out DLCType dlcType))
                            continue;
                        SelectionDLC dlc = SelectionDLC.GetOrCreate(dlcType, record.Id, dlcRecord.Id, dlcRecord.Name);
                        dlc.Selection = selection;
                        dlc.Enabled = dlcRecord.Enabled;
                    }
                }
            });
        }

        // Clean up records for games that are gone
        if (toRemove.Count > 0)
        {
            List<InstalledGameRecord> updated = saved.Except(toRemove).ToList();
            ProgramData.WriteInstalledGames(updated);
        }
    }

    private async Task LoadCustomGames()
    {
        List<CustomGameRecord> customGames = ProgramData.ReadCustomGames();
        if (customGames.Count == 0)
            return;

        List<CustomGameRecord> toRemove = [];
        foreach (CustomGameRecord record in customGames)
        {
            if (string.IsNullOrWhiteSpace(record.RootDirectory) || !record.RootDirectory.DirectoryExists())
            {
                toRemove.Add(record);
                continue;
            }

            if (Selection.FromId(record.Platform, record.Id) is not null)
                continue;

            DetectedCustomGame detected = await CustomGameDetector.DetectAsync(record.RootDirectory);
            if (detected is null)
            {
                toRemove.Add(record);
                continue;
            }

            _ = await AddOrUpdateCustomGameSelectionAsync(detected with
            {
                Name = string.IsNullOrWhiteSpace(record.Name) ? detected.Name : record.Name
            });
        }

        if (toRemove.Count > 0)
            ProgramData.WriteCustomGames(customGames.Except(toRemove));
    }

    private async Task<Selection> AddOrUpdateCustomGameSelectionAsync(DetectedCustomGame detected)
    {
        if (detected is null || Program.IsGameBlocked(detected.Name, detected.RootDirectory))
            return null;

        string displayName = detected.Name;
        StoreAppData steamStoreData = null;
        HashSet<string> steamDlcIds = null;
        if (detected.Platform is Platform.Steam && int.TryParse(detected.Id, out int parsedId) && parsedId > 0)
        {
            steamStoreData = await SteamStore.QueryStoreAPI(detected.Id);
            if (!string.IsNullOrWhiteSpace(steamStoreData?.Name))
                displayName = steamStoreData.Name;
            if (steamStoreData is not null)
                steamDlcIds = await SteamStore.ParseDlcAppIds(steamStoreData);
        }

        Selection result = null;
        Invoke(delegate
        {
            result = Selection.FromId(detected.Platform, detected.Id)
                     ?? Selection.GetOrCreate(
                         detected.Platform,
                         detected.Id,
                         displayName,
                         detected.RootDirectory,
                         detected.DllDirectories,
                         detected.ExecutableDirectories);

            if (detected.Platform is Platform.Steam && detected.DllDirectories.Count == 0)
            {
                result.SteamApiDllMissing = true;
                result.UseProxy = true;
            }

            if (steamStoreData is not null)
            {
                result.Icon ??= steamStoreData.HeaderImage;
                result.Website ??= steamStoreData.Website;
                result.Product ??= "https://store.steampowered.com/app/" + detected.Id;
            }

            result.InstalledUnlocker = result.DetectInstalledUnlocker();
            AddSelectionNode(result);
        });

        if (result is not null && steamDlcIds is { Count: > 0 })
        {
            foreach (string dlcId in steamDlcIds)
            {
                if (Program.Canceled)
                    break;
                string dlcName = await ResolveSteamDlcName(dlcId, displayName, detected.Id);
                Invoke(delegate
                {
                    SelectionDLC dlc = SelectionDLC.GetOrCreate(DLCType.Steam, detected.Id, dlcId, dlcName);
                    dlc.Selection = result;
                });
            }
        }

        return result;
    }

    /// <summary>Fires a one-time async API query for a config-only DLC; only creates the entry if the API confirms it exists.</summary>
    private static void FireConfigDlcApiQuery(MainForm form, Selection selection, string dlcId)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                string apiName = await ResolveSteamDlcName(dlcId, selection.Name, selection.Id);
                if (apiName == "Unknown")
                    apiName = null;
                if (!string.IsNullOrEmpty(apiName))
                {
                    if (form is null || form.Disposing || form.IsDisposed)
                        return;
                    form.Invoke(delegate
                    {
                        if (Program.Canceled)
                            return;
                        SelectionDLC dlc = SelectionDLC.GetOrCreate(DLCType.SteamHidden, selection.Id, dlcId, apiName);
                        dlc.Selection = selection;
                        dlc.Enabled = true;
                    });
                }
            }
            catch
            {
                // Don't create the DLC if the API query fails
            }
        });
    }

    /// <summary>Fires background tasks per installed game to check for new DLCs from store APIs that were released since the last install or scan. Any newly discovered DLCs are added to the tree in a disabled (unchecked) state, since they are not yet configured in the unlocker config files.</summary>
    private static void RefreshNewDLCsForInstalledGames()
    {
        _ = Task.Run(async () =>
        {
            List<Task> refreshTasks = [];
            foreach (Selection selection in Selection.All.Keys)
            {
                if (Program.Canceled)
                    return;
                if (selection.InstalledUnlocker == InstalledUnlocker.None)
                    continue;

                HashSet<string> savedDlcIds = selection.DLC.Select(d => d.Id).ToHashSet();
                Task task = Task.Run(async () =>
                {
                    Stopwatch timer = Stopwatch.StartNew();
                    try
                    {
                        ProgramData.Log.Info($"{DlcRefreshLogPrefix}Checking for new DLCs on {selection.Platform} game \"{selection.Name}\" ({selection.Id}) ...", LogDestination.Scan);
                        foreach (SelectionDLC dlc in selection.DLC)
                            dlc.IsNew = false;
                        HashSet<string> currentDlcIds = [];
                        List<(string id, string name)> newDlcList = [];
                        List<string> discoveredMessages = [];

                        if (selection.Platform == Platform.Steam)
                        {
                            StoreAppData storeAppData = await SteamStore.QueryStoreAPI(selection.Id);
                            if (storeAppData is not null)
                                foreach (string dlcId in await SteamStore.ParseDlcAppIds(storeAppData))
                                    _ = currentDlcIds.Add(dlcId);

                            CmdAppData cmdAppData = await WithTimeout(SteamCMD.GetAppInfo(selection.Id), SteamCmdTimeoutMs);
                            if (cmdAppData is not null)
                                foreach (string dlcId in await SteamCMD.ParseDlcAppIds(cmdAppData))
                                    _ = currentDlcIds.Add(dlcId);

                            foreach (string dlcId in currentDlcIds)
                            {
                                if (savedDlcIds.Contains(dlcId))
                                    continue;
                                string dlcName = await ResolveSteamDlcName(dlcId, selection.Name, selection.Id);
                                newDlcList.Add((dlcId, dlcName));
                                discoveredMessages.Add($"{DlcRefreshLogPrefix}New DLC discovered for \"{selection.Name}\" ({selection.Id}): \"{dlcName}\" ({dlcId})");
                            }
                        }
                        else if (selection.Platform == Platform.Epic)
                        {
                            List<(string id, string name, string product, string icon, string developer)> catalog =
                                await EpicStore.QueryCatalog(selection.Id);
                            foreach (var (id, name, _, _, _) in catalog)
                            {
                                _ = currentDlcIds.Add(id);
                                if (!savedDlcIds.Contains(id))
                                {
                                    newDlcList.Add((id, name ?? "Unknown"));
                                    discoveredMessages.Add($"{DlcRefreshLogPrefix}New DLC discovered for \"{selection.Name}\" ({selection.Id}): \"{name ?? "Unknown"}\" ({id})");
                                }
                            }
                        }

                        if (newDlcList.Count > 0)
                        {
                            MainForm form = MainForm.Current;
                            if (form is null || form.Disposing || form.IsDisposed)
                                return;
                            form.Invoke(delegate
                            {
                                if (Program.Canceled)
                                    return;
                                foreach (string msg in discoveredMessages)
                                    ProgramData.Log.Info(msg, LogDestination.Scan);
                                bool defaultIsUnlocked = selection.ConfigDefaultAppStatus is not null
                                    ? selection.ConfigDefaultAppStatus == "unlocked"
                                    : Program.DefaultAppStatus == DefaultAppStatus.Unlocked;
                                bool newDlcsEnabled = selection.InstalledUnlocker == InstalledUnlocker.SmokeAPI && defaultIsUnlocked;
                                foreach ((string id, string name) in newDlcList)
                                {
                                    DLCType dlcType = selection.Platform switch
                                    {
                                        Platform.Steam => DLCType.Steam,
                                        Platform.Epic => DLCType.Epic,
                                        _ => DLCType.None
                                    };
                                    SelectionDLC dlc = SelectionDLC.GetOrCreate(dlcType, selection.Id, id, name);
                                    dlc.Selection = selection;
                                    dlc.Enabled = newDlcsEnabled;
                                    dlc.IsNew = true;
                                }
                                string state = newDlcsEnabled ? "enabled" : "disabled";
                                ProgramData.Log.Info($"{DlcRefreshLogPrefix}Added {newDlcList.Count} new {state} DLC(s) to the tree for \"{selection.Name}\" ({selection.Id}) in {timer.Elapsed.TotalSeconds:F3}s", LogDestination.Scan);
                            });
                        }
                        else
                            ProgramData.Log.Info($"{DlcRefreshLogPrefix}No new DLCs found for \"{selection.Name}\" ({selection.Id}) — {currentDlcIds.Count} total DLCs known in {timer.Elapsed.TotalSeconds:F3}s", LogDestination.Scan);
                    }
                    catch (Exception e)
                    {
                        ProgramData.Log.Info($"{DlcRefreshLogPrefix}Failed to refresh DLCs for \"{selection.Name}\" ({selection.Id}) after {timer.Elapsed.TotalSeconds:F3}s: {e.Message}", LogDestination.Scan);
                    }
                });
                refreshTasks.Add(task);
            }
            Stopwatch timer = Stopwatch.StartNew();
            await Task.WhenAll(refreshTasks);
            timer.Stop();
            ProgramData.Log.Info($"{DlcRefreshLogPrefix}Background DLC refresh completed for {refreshTasks.Count} installed game(s) in {timer.Elapsed.TotalSeconds:F3}s", LogDestination.Scan);

            // Persist all selections with unlockers so newly discovered DLCs survive restart
            PersistInstalledGames();
        });
    }

    /// <summary>Persists all selections with a detected unlocker to installed.json, preserving existing proxy/extra-protection data so detection does not overwrite prior install state.</summary>
    private static void PersistInstalledGames()
    {
        List<InstalledGameRecord> installedRecords = ProgramData.ReadInstalledGames();
        foreach (Selection selection in Selection.All.Keys)
        {
            if (selection.InstalledUnlocker != InstalledUnlocker.None)
            {
                InstalledGameRecord existing = installedRecords.FirstOrDefault(r =>
                    r.Platform == selection.Platform && r.Id == selection.Id);
                ProgramData.UpsertInstalledGame(selection.ToInstalledGameRecord(existing));
            }
        }
    }

    private void LoadSelections()
    {
        List<(Platform platform, string id, string proxy, ProxyKind kind, bool enabled)> proxyChoices =
            ProgramData.ReadProxyChoices().ToList();
        foreach (Selection selection in Selection.All.Keys)
            if (proxyChoices.Any(c => c.platform == selection.Platform && c.id == selection.Id))
            {
                (Platform platform, string id, string proxy, ProxyKind kind, bool enabled)
                    choice = proxyChoices.First(c => c.platform == selection.Platform && c.id == selection.Id);
                (Platform platform, string id, string proxy, ProxyKind kind, bool enabled) = choice;
                string currentProxy = proxy;
                if (proxy is not null && proxy.Contains('.')) // convert pre-v4.1.0.0 choices
                    proxy.GetProxyInfoFromIdentifier(out currentProxy, out _);
                if (proxy != currentProxy && proxyChoices.Remove(choice)) // convert pre-v4.1.0.0 choices
                    proxyChoices.Add((platform, id, currentProxy, kind, enabled));
                if (currentProxy is null ||
                    (currentProxy == Selection.DefaultProxy && !enabled && !Program.EnableProxyByDefault))
                    _ = proxyChoices.RemoveAll(c => c.platform == platform && c.id == id);
                else
                {
                    selection.UseProxy = enabled;
                    selection.Proxy = currentProxy;
                    selection.ProxyKind = kind;
                    selection.ProxyExplicitlySet = true;
                }
            }
            else if (!selection.SteamApiDllMissing && !selection.ProxyExplicitlySet)
            {
                selection.UseProxy = Program.EnableProxyByDefault;
                selection.Proxy = null;
                selection.ProxyKind = ProxyKind.Native;
            }

        ProgramData.WriteProxyChoices(proxyChoices);

        List<(Platform platform, string id)> extraProtectionChoices =
            ProgramData.ReadExtraProtectionChoices().ToList();
        foreach (Selection selection in Selection.All.Keys)
            selection.UseExtraProtection = extraProtectionChoices.Any(c =>
                c.platform == selection.Platform && c.id == selection.Id);

        ProgramData.WriteExtraProtectionChoices(extraProtectionChoices);

        SyncInstallerConfigs();
        PersistInstalledGames();

        OnProxyChanged();
    }

    /// <summary>
    /// Detect installed unlockers and proxy DLLs, read SmokeAPI/CreamAPI configs, fire API queries for config DLCs,
    /// and merge with persisted installed game records. Must run after selections are populated and unlocker detection
    /// is meaningful (i.e., after <see cref="LoadSavedInstalledGames"/> on the non-scan path).
    /// </summary>
    private static void SyncInstallerConfigs()
    {
        // Detect installed unlockers, proxy DLLs, and read config files — grouped per-game
        foreach (Selection selection in Selection.All.Keys)
        {
            selection.InstalledUnlocker = selection.DetectInstalledUnlocker();
            if (selection.InstalledUnlocker != InstalledUnlocker.None)
            {
                (string name, ProxyKind kind)? detectedProxy = selection.DetectInstalledProxy();
                if (detectedProxy is { } proxy)
                {
                    selection.UseProxy = true;
                    selection.Proxy = proxy.name;
                    selection.ProxyKind = proxy.kind;
                    selection.ProxyExplicitlySet = true;
                }
                else if (!selection.ProxyExplicitlySet && !selection.SteamApiDllMissing)
                {
                    // An existing unlocker without a proxy DLL was not installed in proxy mode; don't
                    // retroactively turn proxying on from the global default.
                    selection.UseProxy = false;
                    selection.Proxy = null;
                    selection.ProxyKind = ProxyKind.Native;
                }
                if (selection.InstalledUnlocker == InstalledUnlocker.SmokeAPI)
                {
                    foreach (string directory in selection.DllDirectories)
                    {
                        HashSet<string> allDlcIds = selection.DLC.Select(d => d.Id).ToHashSet();
                        var (enabledIds, disabledIds, configDefaultAppStatus) = SmokeAPI.ReadConfigDlcIds(directory, allDlcIds);
                        if (enabledIds is not null) // config was found and read
                        {
                            selection.ConfigDefaultAppStatus = configDefaultAppStatus;
                            bool defaultIsUnlocked = configDefaultAppStatus == "unlocked";
                            foreach (SelectionDLC dlc in selection.DLC)
                            {
                                if (enabledIds.Contains(dlc.Id))
                                    dlc.Enabled = true;
                                else if (disabledIds.Contains(dlc.Id))
                                    dlc.Enabled = false;
                                else
                                    dlc.Enabled = defaultIsUnlocked; // not in config — depends on config's default_app_status
                            }
                            break;
                        }
                    }
                }
                else if (selection.InstalledUnlocker == InstalledUnlocker.CreamAPI)
                {
                    foreach (string directory in selection.DllDirectories)
                    {
                        List<(string id, string name)> configDlcs = CreamAPI.ReadConfigDlcs(directory);
                        if (configDlcs is not null)
                        {
                            HashSet<string> configDlcIds = configDlcs.Select(e => e.id).ToHashSet();
                            MainForm form = MainForm.Current;
                            // Sync enabled state for already-known DLCs from the CreamAPI config
                            foreach (SelectionDLC dlc in selection.DLC)
                                dlc.Enabled = configDlcIds.Contains(dlc.Id);
                            // Fire async API queries for config DLCs not already known;
                            // DLC entries are only created if the API confirms they exist
                            foreach ((string id, string name) in configDlcs)
                            {
                                if (!selection.DLC.Any(d => d.Id == id))
                                {
                                    if (form is not null && !form.Disposing && !form.IsDisposed && selection.Platform is Platform.Steam)
                                        FireConfigDlcApiQuery(form, selection, id);
                                }
                            }
                            break;
                        }
                    }
                }
            }
        }

        // Merge with persisted installed game records for any saved games not yet having a detected unlocker
        List<InstalledGameRecord> installedRecords = ProgramData.ReadInstalledGames();
        foreach (InstalledGameRecord record in installedRecords)
        {
            Selection selection = Selection.FromId(record.Platform, record.Id);
            if (selection is null)
                continue;
            if (selection.InstalledUnlocker == InstalledUnlocker.None && record.Unlocker != InstalledUnlocker.None)
                selection.InstalledUnlocker = record.Unlocker;
        }

        RefreshCachedSteamDepotStates();
    }

    private static void RefreshCachedSteamDepotStates()
    {
        foreach (Selection selection in Selection.All.Keys)
        {
            if (selection.Platform is not Platform.Steam || !uint.TryParse(selection.Id, out uint _))
                continue;

            string baseCmdCachePath = $@"{ProgramData.AppInfoPath}\{selection.Id}.cmd.json";
            CmdAppData baseCmdData = null;
            if (baseCmdCachePath.FileExists())
            {
                try
                {
                    baseCmdData = Newtonsoft.Json.JsonConvert.DeserializeObject<CmdAppData>(baseCmdCachePath.ReadFile());
                }
                catch
                {
                    // ignored
                }
            }

            HashSet<string> installedDepots =
                SteamDepotAnalyzer.TryReadInstalledDepotsForGame(selection.Id, selection.RootDirectory);

            foreach (SelectionDLC dlc in selection.DLC)
            {
                if (dlc.DepotState != DlcDepotState.Unknown)
                    continue;

                CmdAppData dlcCmdData = null;
                string dlcCmdCachePath = $@"{ProgramData.AppInfoPath}\{dlc.Id}.cmd.json";
                if (dlcCmdCachePath.FileExists())
                {
                    try
                    {
                        dlcCmdData = Newtonsoft.Json.JsonConvert.DeserializeObject<CmdAppData>(dlcCmdCachePath.ReadFile());
                    }
                    catch
                    {
                        // ignored
                    }
                }

                if (baseCmdData is not null || dlcCmdData is not null)
                    dlc.DepotState = SteamDepotAnalyzer.EvaluateDlcDepotState(
                        dlc.Id, baseCmdData, dlcCmdData, installedDepots);
            }
        }
    }
}
