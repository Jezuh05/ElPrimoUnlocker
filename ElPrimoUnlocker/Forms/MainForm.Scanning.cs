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
using ElPrimoUnlocker.Components;
using ElPrimoUnlocker.Platforms.Epic;
using ElPrimoUnlocker.Platforms.Epic.Heroic;
using ElPrimoUnlocker.Platforms.Paradox;
using ElPrimoUnlocker.Platforms.Steam;
using ElPrimoUnlocker.Platforms.Ubisoft;
using ElPrimoUnlocker.Resources;
using ElPrimoUnlocker.Utility;
using static ElPrimoUnlocker.Resources.Resources;

namespace ElPrimoUnlocker.Forms;

internal sealed partial class MainForm : CustomForm
{
    private static async Task<T> WithTimeout<T>(Task<T> task, int millisecondsTimeout)
    {
        if (await Task.WhenAny(task, Task.Delay(millisecondsTimeout)) == task)
            return await task;
        return default;
    }

    private static async Task<string> ResolveSteamDlcName(string dlcId, string parentGameName = null, string parentGameId = null)
    {
        StoreAppData dlcStore = await SteamStore.QueryStoreAPI(dlcId, isDlc: true, attempts: 0, parentGameName, parentGameId);
        if (dlcStore?.Name is not null)
            return dlcStore.Name;
        CmdAppData dlcCmd = await SteamCMD.GetAppInfo(dlcId, isDlc: true);
        return dlcCmd?.Common?.Name ?? "Unknown";
    }
    private async Task GetApplicablePrograms(IProgress<int> progress, bool uninstallAll = false)
    {
        if (!uninstallAll && (programsToScan is null || programsToScan.Count < 1))
            return;
        int totalGameCount = 0;
        int completeGameCount = 0;

        void AddToRemainingGames(string gameName)
        {
            this.AddToRemainingGames(gameName);
            progress.Report(-Interlocked.Increment(ref totalGameCount));
            progress.Report(completeGameCount);
        }

        void RemoveFromRemainingGames(string gameName)
        {
            this.RemoveFromRemainingGames(gameName);
            progress.Report(Interlocked.Increment(ref completeGameCount));
        }

        if (Program.Canceled)
            return;
        remainingGames.Clear(); // for display purposes only, otherwise ignorable
        remainingDLCs.Clear(); // for display purposes only, otherwise ignorable
        Stopwatch scanTimer = Stopwatch.StartNew();
        double totalLibraryScanSeconds = 0;
        int totalGamesDetected = 0;
        int steamCount = 0, epicCount = 0, ubisoftCount = 0;
        double steamSeconds = 0, epicSeconds = 0, ubiSeconds = 0;
        if (!uninstallAll && programsToScan is { Count: > 0 })
        {
            string platforms = string.Join(", ", programsToScan.Select(p => p.platform.ToString()).Distinct());
            ProgramData.Log.Info($"[Scan] User selected {programsToScan.Count} game(s) for scanning on {platforms}", LogDestination.Scan);
        }
        List<Task> appTasks = new();
        if (uninstallAll || programsToScan.Any(c => c.platform is Platform.Paradox))
        {
            AddToRemainingGames("Paradox Launcher");
            HashSet<string> dllDirectories =
                await ParadoxLauncher.InstallPath.GetDllDirectoriesFromGameDirectory(Platform.Paradox);
            if (dllDirectories is not null)
            {
                Selection selection = Selection.GetOrCreate(Platform.Paradox, "PL", "Paradox Launcher",
                    ParadoxLauncher.InstallPath, dllDirectories,
                    await ParadoxLauncher.InstallPath.GetExecutableDirectories(validFunc: path =>
                        !Path.GetFileName(path).Contains("bootstrapper")));
                if (uninstallAll)
                    selection.Enabled = true;
                else if (selection.TreeNode.TreeView is null)
                    AddSelectionNode(selection);
                RemoveFromRemainingGames("Paradox Launcher");
            }
        }

        int steamGamesToCheck;
        TaskCompletionSource gameQueriesDone = new();
        if (uninstallAll || programsToScan.Any(c => c.platform is Platform.Steam))
        {
            Stopwatch steamLibTimer = Stopwatch.StartNew();
            List<(string appId, string name, string branch, int buildId, string gameDirectory)> steamGames =
                await SteamLibrary.GetGames();
            steamLibTimer.Stop();
            steamCount = steamGames.Count;
            steamSeconds = steamLibTimer.Elapsed.TotalSeconds;
            totalLibraryScanSeconds += steamSeconds;
            ProgramData.Log.Info($"[Steam] Scanned library: {steamCount} games in {steamSeconds:F3}s", LogDestination.Scan);
            totalGamesDetected += steamCount;
            int steamToProcess = 0, steamBlocked = 0, steamNotSelected = 0;
            steamGamesToCheck = steamGames.Count;
            foreach ((string appId, string name, string branch, int buildId, string gameDirectory) in steamGames)
            {
                if (Program.Canceled)
                    return;
                if (!uninstallAll)
                {
                    var blockReason = Program.GetGameBlockedReason(name, gameDirectory);
                    if (blockReason is not null)
                    {
                        steamBlocked++;
                        ProgramData.Log.Info($"[Steam] Skipping blocked game: {name} ({appId}) — {blockReason}", LogDestination.Scan);
                        _ = Interlocked.Decrement(ref steamGamesToCheck);
                        continue;
                    }
                    if (!programsToScan.Any(c => c.platform is Platform.Steam && c.id == appId))
                    {
                        steamNotSelected++;
                        _ = Interlocked.Decrement(ref steamGamesToCheck);
                        continue;
                    }
                }
                steamToProcess++;
                AddToRemainingGames(name);
                Task task = Task.Run(async () =>
                {
                    if (Program.Canceled)
                        return;
                    HashSet<string> dllDirectories =
                        await gameDirectory.GetDllDirectoriesFromGameDirectory(Platform.Steam);
                    bool steamApiDllMissing = dllDirectories is null;
                    if (steamApiDllMissing)
                    {
                        dllDirectories = [];
                        ProgramData.Log.Info($"[Steam] {name} ({appId}): no steam_api.dll or steam_api64.dll found — forced proxying will be used", LogDestination.Scan);
                        if (uninstallAll)
                        {
                            _ = Interlocked.Decrement(ref steamGamesToCheck);
                            RemoveFromRemainingGames(name);
                            return;
                        }
                    }

                    if (uninstallAll)
                    {
                        Selection bareSelection = Selection.GetOrCreate(Platform.Steam, appId, name, gameDirectory,
                            dllDirectories,
                            await gameDirectory.GetExecutableDirectories(true));
                        bareSelection.Enabled = true;
                        RemoveFromRemainingGames(name);
                        return;
                    }

                    if (Program.Canceled)
                        return;
                    StoreAppData storeAppData = await SteamStore.QueryStoreAPI(appId);
                    _ = Interlocked.Decrement(ref steamGamesToCheck);
                    if (Volatile.Read(ref steamGamesToCheck) == 0)
                        gameQueriesDone.TrySetResult();
                    CmdAppData cmdAppData = await WithTimeout(SteamCMD.GetAppInfo(appId, branch, buildId), SteamCmdTimeoutMs);
                    if (storeAppData is null && cmdAppData is null)
                    {
                        ProgramData.Log.Info($"[Steam] Skipping {name} ({appId}): no store data from Steam Store or SteamCMD — unable to determine DLCs", LogDestination.Scan);
                        RemoveFromRemainingGames(name);
                        return;
                    }

                    if (Program.Canceled)
                        return;
                    ConcurrentDictionary<SelectionDLC, byte> dlc = new();
                    List<Task> dlcTasks = [];
                    HashSet<string> dlcIds = [];
                    if (storeAppData is not null)
                        foreach (string dlcId in await SteamStore.ParseDlcAppIds(storeAppData))
                            _ = dlcIds.Add(dlcId);
                    if (cmdAppData is not null)
                        foreach (string dlcId in await SteamCMD.ParseDlcAppIds(cmdAppData))
                            _ = dlcIds.Add(dlcId);
                    HashSet<string> installedDepots =
                        SteamDepotAnalyzer.TryReadInstalledDepotsForGame(appId, gameDirectory);
                    if (dlcIds.Count > 0)
                    {
                        await SteamPicsClient.PrefetchAppsAsync(dlcIds, isDlc: true);
                        foreach (string dlcAppId in dlcIds)
                        {
                            if (Program.Canceled)
                                return;
                            AddToRemainingDLCs(dlcAppId);
                            Task task = Task.Run(async () =>
                            {
                                if (Program.Canceled)
                                    return;
                                while (!Program.Canceled)
                                {
                                    Task completed = await Task.WhenAny(gameQueriesDone.Task, Task.Delay(250));
                                    if (completed == gameQueriesDone.Task)
                                        break;
                                }
                                if (Program.Canceled)
                                    return;
                                string fullGameAppId = null;
                                string dlcName = null;
                                string dlcIcon = null;
                                bool onSteamStore = false;
                                StoreAppData dlcStoreAppData = await SteamStore.QueryStoreAPI(dlcAppId, true, 0, name, appId);
                                CmdAppData dlcCmdAppData = null;
                                if (dlcStoreAppData is not null)
                                {
                                    dlcName = dlcStoreAppData.Name;
                                    dlcIcon = dlcStoreAppData.HeaderImage;
                                    onSteamStore = true;
                                    fullGameAppId = dlcStoreAppData.FullGame?.AppId;
                                    (_, dlcCmdAppData) = await SteamPicsClient.TryQueryAppAsync(dlcAppId, isDlc: true);
                                }
                                else
                                {
                                    dlcCmdAppData = await SteamCMD.GetAppInfo(dlcAppId, isDlc: true);
                                    if (dlcCmdAppData is not null)
                                    {
                                        dlcName = dlcCmdAppData.Common?.Name;
                                        string dlcIconStaticId = dlcCmdAppData.Common?.Icon;
                                        dlcIconStaticId ??= dlcCmdAppData.Common?.LogoSmall;
                                        dlcIconStaticId ??= dlcCmdAppData.Common?.Logo;
                                        if (dlcIconStaticId is not null)
                                            dlcIcon = IconGrabber.SteamAppImagesPath +
                                                      @$"\{dlcAppId}\{dlcIconStaticId}.jpg";
                                        fullGameAppId = dlcCmdAppData.Common?.Parent;
                                    }
                                }

                                if (fullGameAppId != null && fullGameAppId != appId)
                                {
                                    string fullGameName = null;
                                    string fullGameIcon = null;
                                    bool fullGameOnSteamStore = false;
                                    StoreAppData fullGameStoreAppData =
                                        await SteamStore.QueryStoreAPI(fullGameAppId, true, 0, null, null);
                                    if (fullGameStoreAppData is not null)
                                    {
                                        fullGameName = fullGameStoreAppData.Name;
                                        fullGameIcon = fullGameStoreAppData.HeaderImage;
                                        fullGameOnSteamStore = true;
                                    }
                                    else
                                    {
                                        CmdAppData fullGameAppInfo = await SteamCMD.GetAppInfo(fullGameAppId);
                                        if (fullGameAppInfo is not null)
                                        {
                                            fullGameName = fullGameAppInfo.Common?.Name;
                                            string fullGameIconStaticId = fullGameAppInfo.Common?.Icon;
                                            fullGameIconStaticId ??= fullGameAppInfo.Common?.LogoSmall;
                                            fullGameIconStaticId ??= fullGameAppInfo.Common?.Logo;
                                            if (fullGameIconStaticId is not null)
                                                dlcIcon = IconGrabber.SteamAppImagesPath +
                                                          @$"\{fullGameAppId}\{fullGameIconStaticId}.jpg";
                                        }
                                    }

                                    if (Program.Canceled)
                                        return;
                                    if (!string.IsNullOrWhiteSpace(fullGameName) && fullGameAppId != dlcAppId && !Selection.FromId(Platform.Steam, appId)?.DLCById.ContainsKey(fullGameAppId) == true)
                                    {
                                        SelectionDLC fullGameDlc = SelectionDLC.GetOrCreate(
                                            fullGameOnSteamStore ? DLCType.Steam : DLCType.SteamHidden, appId,
                                            fullGameAppId, fullGameName);
                                        fullGameDlc.Icon = fullGameIcon;
                                        _ = dlc.TryAdd(fullGameDlc, default);
                                    }
                                }

                                if (Program.Canceled)
                                    return;
                                if (string.IsNullOrWhiteSpace(dlcName))
                                    dlcName = "Unknown";
                                SelectionDLC _dlc = SelectionDLC.GetOrCreate(
                                    onSteamStore ? DLCType.Steam : DLCType.SteamHidden, appId, dlcAppId, dlcName);
                                _dlc.Icon = dlcIcon;
                                _dlc.DepotState = SteamDepotAnalyzer.EvaluateDlcDepotState(
                                    dlcAppId, cmdAppData, dlcCmdAppData, installedDepots);
                                _ = dlc.TryAdd(_dlc, default);
                                RemoveFromRemainingDLCs(dlcAppId);
                            });
                            dlcTasks.Add(task);
                        }
                    }
                    else
                    {
                        ProgramData.Log.Info($"[Steam] Skipping {name} ({appId}): no DLC entries found in store data", LogDestination.Scan);
                        RemoveFromRemainingGames(name);
                        return;
                    }

                    if (Program.Canceled)
                        return;
                    foreach (Task task in dlcTasks)
                    {
                        if (Program.Canceled)
                            return;
                        await task;
                    }

                    gameQueriesDone.TrySetResult();
                    if (dlc.IsEmpty)
                    {
                        ProgramData.Log.Info($"[Steam] Skipping {name} ({appId}): no DLCs remained after processing", LogDestination.Scan);
                        RemoveFromRemainingGames(name);
                        return;
                    }

                    Selection selection = Selection.GetOrCreate(Platform.Steam, appId, storeAppData?.Name ?? name,
                        gameDirectory, dllDirectories,
                        await gameDirectory.GetExecutableDirectories(true));
                    selection.SteamApiDllMissing = steamApiDllMissing;
                    if (steamApiDllMissing)
                    {
                        selection.UseProxy = true;
                        bool has64 = selection.ExecutableDirectories.Any(d => d.binaryType == BinaryType.BIT64);
                        bool has32 = selection.ExecutableDirectories.Any(d => d.binaryType == BinaryType.BIT32);
                        string dllName = (has64, has32) switch
                        {
                            (true, true) => "steam_api.dll / steam_api64.dll",
                            (true, false) => "steam_api64.dll",
                            _ => "steam_api.dll"
                        };
                        selection.TreeNode.ToolTipText = L.Get(
                            dllName + " was not detected in the game directory. Only proxy installation is available.",
                            "No se detectó " + dllName + " en la carpeta del juego. Solo está disponible la instalación en modo Proxy.");
                    }
                    selection.Product = "https://store.steampowered.com/app/" + appId;
                    selection.Icon = IconGrabber.SteamAppImagesPath + @$"\{appId}\{cmdAppData?.Common?.Icon}.jpg";
                    selection.SubIcon = storeAppData?.HeaderImage ?? IconGrabber.SteamAppImagesPath
                        + @$"\{appId}\{cmdAppData?.Common?.ClientIcon}.ico";
                    selection.Publisher = storeAppData?.Publishers?.FirstOrDefault() ?? cmdAppData?.Extended?.Publisher;
                    selection.Website = storeAppData?.Website;
                    if (Program.Canceled)
                        return;
                    Invoke(delegate
                    {
                        if (Program.Canceled)
                            return;
                        if (selection.TreeNode.TreeView is null)
                            AddSelectionNode(selection);
                        foreach ((SelectionDLC dlc, _) in dlc)
                        {
                            if (Program.Canceled)
                                return;
                            dlc.Selection = selection;
                        }
                    });
                    if (Program.Canceled)
                        return;
                    RemoveFromRemainingGames(name);
                });
                appTasks.Add(task);
            }
            if (!uninstallAll)
                ProgramData.Log.Info($"[Steam] Will process {steamToProcess} selected game(s) for DLC scan ({steamBlocked} blocked, {steamNotSelected} not in current selection)", LogDestination.Scan);
        }

        if (uninstallAll || programsToScan.Any(c => c.platform is Platform.Epic))
        {
            Stopwatch epicLibTimer = Stopwatch.StartNew();
            List<Manifest> epicGames = await EpicLibrary.GetGames();
            epicLibTimer.Stop();
            epicCount = epicGames.Count;
            epicSeconds = epicLibTimer.Elapsed.TotalSeconds;
            totalLibraryScanSeconds += epicSeconds;
            ProgramData.Log.Info($"[Epic] Scanned library: {epicCount} games in {epicSeconds:F3}s", LogDestination.Scan);
            totalGamesDetected += epicCount;
            int epicToProcess = 0, epicBlocked = 0, epicNotSelected = 0;
            foreach (Manifest manifest in epicGames)
            {
                string @namespace = manifest.CatalogNamespace;
                string name = manifest.DisplayName;
                string directory = manifest.InstallLocation;
                if (Program.Canceled)
                    return;
                if (!uninstallAll)
                {
                    var blockReason = Program.GetGameBlockedReason(name, directory);
                    if (blockReason is not null)
                    {
                        epicBlocked++;
                        ProgramData.Log.Info($"[Epic] Skipping blocked game: {name} ({@namespace}) — {blockReason}", LogDestination.Scan);
                        continue;
                    }
                    if (!programsToScan.Any(c => c.platform is Platform.Epic && c.id == @namespace))
                    {
                        epicNotSelected++;
                        continue;
                    }
                }
                epicToProcess++;
                AddToRemainingGames(name);
                Task task = Task.Run(async () =>
                {
                    if (Program.Canceled)
                        return;
                    HashSet<string> dllDirectories = await directory.GetDllDirectoriesFromGameDirectory(Platform.Epic);
                    if (dllDirectories is null)
                    {
                        ProgramData.Log.Info($"[Epic] Skipping {name} ({@namespace}): no EOSSDK-Win32-Shipping.dll or EOSSDK-Win64-Shipping.dll found. Game directory may be incomplete", LogDestination.Scan);
                        RemoveFromRemainingGames(name);
                        return;
                    }

                    if (uninstallAll)
                    {
                        Selection bareSelection = Selection.GetOrCreate(Platform.Epic, @namespace, name, directory,
                            dllDirectories,
                            await directory.GetExecutableDirectories(true));
                        bareSelection.Enabled = true;
                        RemoveFromRemainingGames(name);
                        return;
                    }

                    if (Program.Canceled)
                        return;
                    List<Task> dlcTasks = new();
                    ConcurrentDictionary<SelectionDLC, byte> catalogItems = new();
                    List<(string id, string name, string product, string icon, string developer)> catalogIds =
                        await EpicStore.QueryCatalog(@namespace);
                    if (catalogIds.Count > 0)
                        foreach ((string id, string name, string product, string icon, string developer) in catalogIds)
                        {
                            if (Program.Canceled)
                                return;
                            AddToRemainingDLCs(id);
                            Task task = Task.Run(() =>
                            {
                                if (Program.Canceled)
                                    return;
                                SelectionDLC catalogItem = SelectionDLC.GetOrCreate(DLCType.Epic, @namespace, id, name);
                                catalogItem.Icon = icon;
                                catalogItem.Product = product;
                                catalogItem.Publisher = developer;
                                _ = catalogItems.TryAdd(catalogItem, default);
                                RemoveFromRemainingDLCs(id);
                            });
                            dlcTasks.Add(task);
                        }

                    if (Program.Canceled)
                        return;
                    foreach (Task task in dlcTasks)
                    {
                        if (Program.Canceled)
                            return;
                        await task;
                    }

                    if (catalogItems.IsEmpty)
                    {
                        ProgramData.Log.Info($"[Epic] Skipping {name} ({@namespace}): no catalog/DLC entries found", LogDestination.Scan);
                        RemoveFromRemainingGames(name);
                        return;
                    }

                    Selection selection = Selection.GetOrCreate(Platform.Epic, @namespace, name, directory,
                        dllDirectories,
                        await directory.GetExecutableDirectories(true));
                    foreach ((SelectionDLC dlc, _) in catalogItems.Where(dlc => dlc.Key.Name == selection.Name))
                    {
                        if (Program.Canceled)
                            return;
                        selection.Product = "https://www.epicgames.com/store/product/" + dlc.Product;
                        selection.Icon = dlc.Icon;
                        selection.Publisher = dlc.Publisher;
                    }

                    if (Program.Canceled)
                        return;
                    Invoke(delegate
                    {
                        if (Program.Canceled)
                            return;
                        if (selection.TreeNode.TreeView is null)
                            AddSelectionNode(selection);
                        if (catalogItems.IsEmpty)
                            return;
                        foreach ((SelectionDLC dlc, _) in catalogItems)
                        {
                            if (Program.Canceled)
                                return;
                            dlc.Selection = selection;
                        }
                    });
                    if (Program.Canceled)
                        return;
                    RemoveFromRemainingGames(name);
                });
                appTasks.Add(task);
            }
            if (!uninstallAll)
                ProgramData.Log.Info($"[Epic] Will process {epicToProcess} selected game(s) for DLC scan ({epicBlocked} blocked, {epicNotSelected} not in current selection)", LogDestination.Scan);
        }

        if (uninstallAll || programsToScan.Any(c => c.platform is Platform.Ubisoft))
        {
            Stopwatch ubiLibTimer = Stopwatch.StartNew();
            List<(string gameId, string name, string gameDirectory)> ubisoftGames = await UbisoftLibrary.GetGames();
            ubiLibTimer.Stop();
            ubisoftCount = ubisoftGames.Count;
            ubiSeconds = ubiLibTimer.Elapsed.TotalSeconds;
            totalLibraryScanSeconds += ubiSeconds;
            ProgramData.Log.Info($"[Ubisoft] Scanned library: {ubisoftCount} games in {ubiSeconds:F3}s", LogDestination.Scan);
            totalGamesDetected += ubisoftCount;
            int ubiToProcess = 0, ubiBlocked = 0, ubiNotSelected = 0;
            foreach ((string gameId, string name, string gameDirectory) in ubisoftGames)
            {
                if (Program.Canceled)
                    return;
                if (!uninstallAll)
                {
                    var blockReason = Program.GetGameBlockedReason(name, gameDirectory);
                    if (blockReason is not null)
                    {
                        ubiBlocked++;
                        ProgramData.Log.Info($"[Ubisoft] Skipping blocked game: {name} ({gameId}) — {blockReason}", LogDestination.Scan);
                        continue;
                    }
                    if (!programsToScan.Any(c => c.platform is Platform.Ubisoft && c.id == gameId))
                    {
                        ubiNotSelected++;
                        continue;
                    }
                }
                ubiToProcess++;
                AddToRemainingGames(name);
                Task task = Task.Run(async () =>
                {
                    if (Program.Canceled)
                        return;
                    HashSet<string> dllDirectories =
                        await gameDirectory.GetDllDirectoriesFromGameDirectory(Platform.Ubisoft);
                    if (dllDirectories is null)
                    {
                        ProgramData.Log.Info($"[Ubisoft] Skipping {name} ({gameId}): no uplay_r1_loader.dll or uplay_r1_loader64.dll found", LogDestination.Scan);
                        RemoveFromRemainingGames(name);
                        return;
                    }

                    if (uninstallAll)
                    {
                        Selection bareSelection = Selection.GetOrCreate(Platform.Ubisoft, gameId, name, gameDirectory,
                            dllDirectories,
                            await gameDirectory.GetExecutableDirectories(true));
                        bareSelection.Enabled = true;
                        RemoveFromRemainingGames(name);
                        return;
                    }

                    if (Program.Canceled)
                        return;
                    Selection selection = Selection.GetOrCreate(Platform.Ubisoft, gameId, name, gameDirectory,
                        dllDirectories,
                        await gameDirectory.GetExecutableDirectories(true));
                    selection.Icon = IconGrabber.GetDomainFaviconUrl("store.ubi.com");
                    Invoke(delegate
                    {
                        if (Program.Canceled)
                            return;
                        if (selection.TreeNode.TreeView is null)
                            AddSelectionNode(selection);
                    });
                    if (Program.Canceled)
                        return;
                    RemoveFromRemainingGames(name);
                });
                appTasks.Add(task);
            }
            if (!uninstallAll)
                ProgramData.Log.Info($"[Ubisoft] Will process {ubiToProcess} selected game(s) ({ubiBlocked} blocked, {ubiNotSelected} not in current selection)", LogDestination.Scan);
        }

        Stopwatch gameDlcTimer = Stopwatch.StartNew();
        await Task.WhenAll(appTasks);
        gameDlcTimer.Stop();

        gameQueriesDone.TrySetResult();

        scanTimer.Stop();
        if (!uninstallAll)
        {
            if (steamCount > 0)
                ProgramData.Log.Info($"[Steam] Total games detected: {steamCount} in {(steamSeconds >= 60 ? $"{steamSeconds / 60:F1} minutes" : $"{steamSeconds:F3}s")}", LogDestination.Scan);
            if (epicCount > 0)
                ProgramData.Log.Info($"[Epic] Total games detected: {epicCount} in {(epicSeconds >= 60 ? $"{epicSeconds / 60:F1} minutes" : $"{epicSeconds:F3}s")}", LogDestination.Scan);
            if (ubisoftCount > 0)
                ProgramData.Log.Info($"[Ubisoft] Total games detected: {ubisoftCount} in {(ubiSeconds >= 60 ? $"{ubiSeconds / 60:F1} minutes" : $"{ubiSeconds:F3}s")}", LogDestination.Scan);
        }
        ProgramData.Log.Info($"[Scan] Game and DLC data gathering: {gameDlcTimer.Elapsed.TotalSeconds:F3}s", LogDestination.Scan);
        ProgramData.Log.Info($"[Scan] Scan completed in {scanTimer.Elapsed.TotalSeconds:F3}s", LogDestination.Scan);
    }

    /// <summary>Re-queries store/SteamCMD data for a single game and adds any newly-discovered DLCs to the tree. Does not remove existing DLCs.</summary>
    private static async Task RefreshSingleGameData(Selection selection)
    {
        if (selection.Platform == Platform.Steam)
        {
            StoreAppData storeAppData = await SteamStore.QueryStoreAPI(selection.Id);
            CmdAppData cmdAppData = await SteamCMD.GetAppInfo(selection.Id);
            HashSet<string> currentDlcIds = [];
            if (storeAppData is not null)
                foreach (string dlcId in await SteamStore.ParseDlcAppIds(storeAppData))
                    _ = currentDlcIds.Add(dlcId);
            if (cmdAppData is not null)
                foreach (string dlcId in await SteamCMD.ParseDlcAppIds(cmdAppData))
                    _ = currentDlcIds.Add(dlcId);
            HashSet<string> existingIds = selection.DLC.Select(d => d.Id).ToHashSet();
            foreach (string dlcId in currentDlcIds)
            {
                if (existingIds.Contains(dlcId))
                    continue;
                string jsonCache = $@"{ProgramData.AppInfoPath}\{dlcId}.json";
                string cmdJsonCache = $@"{ProgramData.AppInfoPath}\{dlcId}.cmd.json";
                jsonCache.DeleteFile();
                cmdJsonCache.DeleteFile();
                string dlcName = await ResolveSteamDlcName(dlcId, selection.Name, selection.Id);
                ProgramData.Log.Info($"[Refresh] Discovered new DLC \"{dlcName}\" ({dlcId}) for \"{selection.Name}\"");
                SelectionDLC dlc = SelectionDLC.GetOrCreate(DLCType.Steam, selection.Id, dlcId, dlcName);
                dlc.Selection = selection;
            }
        }
        else if (selection.Platform == Platform.Epic)
        {
            List<(string id, string name, string product, string icon, string developer)> catalog =
                await EpicStore.QueryCatalog(selection.Id);
            HashSet<string> existingIds = selection.DLC.Select(d => d.Id).ToHashSet();
            foreach ((string id, string name, string product, string icon, string developer) in catalog)
            {
                if (existingIds.Contains(id))
                    continue;
                SelectionDLC dlc = SelectionDLC.GetOrCreate(DLCType.Epic, selection.Id, id, name);
                dlc.Product = product;
                dlc.Icon = icon;
                dlc.Publisher = developer;
                dlc.Selection = selection;
            }
        }
    }

    /// <summary>Re-queries the name for a single DLC and updates it in the tree.</summary>
    private static async Task RefreshSingleDlcData(SelectionDLC dlc)
    {
        if (dlc.Type is DLCType.Steam or DLCType.SteamHidden)
        {
            string jsonCache = $@"{ProgramData.AppInfoPath}\{dlc.Id}.json";
            string cmdJsonCache = $@"{ProgramData.AppInfoPath}\{dlc.Id}.cmd.json";
            jsonCache.DeleteFile();
            cmdJsonCache.DeleteFile();
            string name = await ResolveSteamDlcName(dlc.Id, dlc.Selection?.Name, dlc.Selection?.Id);
            string gameName = dlc.Selection?.Name ?? "Unknown";
            if (name != "Unknown")
            {
                dlc.Name = name;
                ProgramData.Log.Info($"[Refresh] Resolved DLC \"{name}\" ({dlc.Id}) for \"{gameName}\"");
            }
            else
                ProgramData.Log.Info($"[Refresh] Could not resolve DLC ({dlc.Id}) for \"{gameName}\"");
        }
    }
}
