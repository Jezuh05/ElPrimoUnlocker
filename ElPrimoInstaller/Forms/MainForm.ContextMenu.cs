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
    internal void OnNodeRightClick(TreeNode node, Point location)
        => Invoke(() =>
        {
            ContextMenuStrip contextMenuStrip = new();
            contextMenuStrip.Closed += (_, _) => BeginInvoke(() => contextMenuStrip.Dispose());
            ThemeManager.ApplyContextMenu(contextMenuStrip);
            ToolStripItemCollection items = contextMenuStrip.Items;
            string id = node.Name;
            Platform platform = (Platform)node.Tag;
            Selection selection = Selection.FromId(platform, id);
            SelectionDLC dlc = null;
            if (selection is null)
                dlc = SelectionDLC.FromId((DLCType)node.Tag, node.Parent?.Name, id);
            Selection dlcParentSelection = null;
            if (dlc is not null)
                dlcParentSelection = dlc.Selection;
            if (selection is null && dlcParentSelection is null)
                return;
            ContextMenuItem header = id == "PL"
                ? new(node.Text, "Paradox Launcher")
                : selection is not null
                    ? new(node.Text, (id, selection.Icon))
                    : new(node.Text, (id, dlc.Icon), (id, dlcParentSelection.Icon));
            _ = items.Add(header);
            string appInfoVDF = $@"{SteamCMD.AppInfoPath}\{id}.vdf";
            string appInfoCmdJSON = $@"{SteamCMD.AppInfoPath}\{id}.cmd.json";
            string appInfoJSON = $@"{SteamCMD.AppInfoPath}\{id}.json";
            string cooldown = $@"{ProgramData.CooldownPath}\{id}.txt";
            if (appInfoVDF.FileExists() || appInfoCmdJSON.FileExists() || appInfoJSON.FileExists())
            {
                List<ContextMenuItem> queries = [];
                if (appInfoJSON.FileExists())
                {
                    string label = selection is null || selection.Platform is Platform.Steam
                        ? L.Get("Open Steam Store Query", "Abrir consulta de Steam Store")
                        : selection.Platform is Platform.Epic
                            ? L.Get("Open Epic GraphQL Query", "Abrir consulta GraphQL de Epic")
                            : L.Get("Open Query", "Abrir consulta");
                    queries.Add(new(label, "Notepad",
                        (_, _) => Diagnostics.OpenFileInNotepad(appInfoJSON)));
                }

                if (appInfoCmdJSON.FileExists())
                    queries.Add(new(L.Get("Open PICS / SteamCMD Query", "Abrir consulta PICS / SteamCMD"), "Notepad",
                        (_, _) => Diagnostics.OpenFileInNotepad(appInfoCmdJSON)));

                if (appInfoVDF.FileExists())
                    queries.Add(new(L.Get("Open SteamCMD VDF Query", "Abrir consulta VDF de SteamCMD"), "Notepad",
                        (_, _) => Diagnostics.OpenFileInNotepad(appInfoVDF)));

                if (queries.Count > 0)
                {
                    _ = items.Add(new ToolStripSeparator());
                    foreach (ContextMenuItem query in queries)
                        _ = items.Add(query);
                    bool isGameNode = selection is not null;
                    _ = items.Add(new ContextMenuItem(
                        isGameNode
                            ? L.Get("Refresh Game Data", "Actualizar datos del juego")
                            : L.Get("Refresh DLC Data", "Actualizar datos del DLC"),
                        "Command Prompt", async (_, _) =>
                    {
                        ProgramData.Log.Info($"[Refresh] Refreshing {(isGameNode ? $"game \"{selection.Name}\"" : $"DLC \"{dlc.Name}\"")} data ...");
                        appInfoVDF.DeleteFile();
                        appInfoCmdJSON.DeleteFile();
                        appInfoJSON.DeleteFile();
                        cooldown.DeleteFile();
                        SteamPicsClient.InvalidateApp(id);
                        ProgramData.InvalidateCooldown(id);
                        if (isGameNode)
                        {
                            foreach (SelectionDLC childDlc in selection.DLC)
                            {
                                SteamPicsClient.InvalidateApp(childDlc.Id);
                                ProgramData.InvalidateCooldown(childDlc.Id);
                            }
                            await RefreshSingleGameData(selection);
                            int refreshed = 0;
                            foreach (SelectionDLC dlc in selection.DLC)
                            {
                                await RefreshSingleDlcData(dlc);
                                refreshed++;
                            }
                            ProgramData.Log.Info($"[Refresh] Refreshed {refreshed} DLC(s) for \"{selection.Name}\"");
                        }
                        else
                        {
                            await RefreshSingleDlcData(dlc);
                            ProgramData.Log.Info($"[Refresh] Refreshed DLC \"{dlc.Name}\"");
                        }
                    }));
                }
            }

            if (selection is not null)
            {
                if (Diagnostics.CanLaunchGame(selection))
                {
                    _ = items.Add(new ToolStripSeparator());
                    _ = items.Add(new ContextMenuItem(
                        L.Get("Launch Game", "Iniciar juego"),
                        (id, selection.Icon),
                        "Command Prompt",
                        (_, _) => Diagnostics.LaunchGame(selection)));
                    if (Diagnostics.CanValidateSteamGame(selection))
                    {
                        _ = items.Add(new ContextMenuItem(
                            L.Get("Verify Files in Steam", "Verificar archivos en Steam"),
                            "Steam Store",
                            (_, _) => Diagnostics.ValidateSteamGame(selection)));
                    }
                }

                if (id == "PL")
                {
                    _ = items.Add(new ToolStripSeparator());

                    async void EventHandler(object sender, EventArgs e)
                    {
                        _ = await ParadoxLauncher.Repair(this, selection);
                        Program.Canceled = false;
                    }

                    _ = items.Add(new ContextMenuItem(L.Get("Repair", "Reparar"), "Command Prompt", EventHandler));
                }

                if (ProgramData.IsCustomGame(selection.Platform, selection.Id))
                {
                    _ = items.Add(new ToolStripSeparator());
                    _ = items.Add(new ContextMenuItem(
                        L.Get("Remove Custom Folder", "Quitar carpeta manual"),
                        "Command Prompt",
                        (_, _) =>
                        {
                            _ = ProgramData.RemoveCustomGame(selection.Platform, selection.Id);
                            selection.Remove();
                            bool hasGames = !Selection.All.IsEmpty;
                            SetGameTreesEnabled(hasGames);
                            allCheckBox.Enabled = hasGames;
                            noneFoundLabel.Visible = !hasGames;
                            installButton.Enabled = Selection.AllEnabled.Any();
                            uninstallButton.Enabled = installButton.Enabled;
                            UpdateGamesLayoutTexts();
                            InvalidateGameTrees();
                        }));
                }

                _ = items.Add(new ToolStripSeparator());
                _ = items.Add(new ContextMenuItem(L.Get("Open Root Directory", "Abrir carpeta raíz"), "File Explorer",
                    (_, _) => Diagnostics.OpenDirectoryInFileExplorer(selection.RootDirectory)));
                int executables = 0;
                foreach ((string directory, BinaryType binaryType) in selection.ExecutableDirectories)
                    _ = items.Add(new ContextMenuItem(
                        L.Get(
                            $"Open Executable Directory #{++executables} ({(binaryType == BinaryType.BIT32 ? "32" : "64")}-bit)",
                            $"Abrir carpeta de ejecutable #{executables} ({(binaryType == BinaryType.BIT32 ? "32" : "64")}-bit)"),
                        "File Explorer", (_, _) => Diagnostics.OpenDirectoryInFileExplorer(directory)));
                HashSet<string> directories = selection.DllDirectories;
                int steam = 0, epic = 0, r1 = 0, r2 = 0;
                if (selection.Platform is Platform.Steam or Platform.Paradox)
                    foreach (string directory in directories)
                    {
                        directory.GetSmokeApiComponents(out string api32, out string api32_o, out string api64,
                            out string api64_o, out string old_config,
                            out string config, out string old_log, out string log, out string cache);
                        if (api32.FileExists() || api32_o.FileExists() || api64.FileExists() || api64_o.FileExists() ||
                            old_config.FileExists()
                            || config.FileExists() || old_log.FileExists() || log.FileExists() || cache.FileExists())
                        {
                            int idx = ++steam;
                            _ = items.Add(new ContextMenuItem(
                                L.Get($"Open Steamworks Directory #{idx}", $"Abrir carpeta de Steamworks #{idx}"),
                                "File Explorer",
                                (_, _) => Diagnostics.OpenDirectoryInFileExplorer(directory)));
                        }
                    }

                if (selection.Platform is Platform.Epic or Platform.Paradox)
                    foreach (string directory in directories)
                    {
                        directory.GetScreamApiComponents(out string api32, out string api32_o, out string api64,
                            out string api64_o, out string old_config, out string config,
                            out string old_log, out string log);
                        if (api32.FileExists() || api32_o.FileExists() || api64.FileExists() || api64_o.FileExists() ||
                            config.FileExists() || log.FileExists())
                        {
                            int idx = ++epic;
                            _ = items.Add(new ContextMenuItem(
                                L.Get($"Open EOS Directory #{idx}", $"Abrir carpeta de EOS #{idx}"),
                                "File Explorer",
                                (_, _) => Diagnostics.OpenDirectoryInFileExplorer(directory)));
                        }
                    }

                if (selection.Platform is Platform.Ubisoft)
                    foreach (string directory in directories)
                    {
                        directory.GetUplayR1Components(out string api32, out string api32_o, out string api64,
                            out string api64_o, out string config,
                            out string log);
                        if (api32.FileExists() || api32_o.FileExists() || api64.FileExists() || api64_o.FileExists() ||
                            config.FileExists() || log.FileExists())
                        {
                            int idx = ++r1;
                            _ = items.Add(new ContextMenuItem(
                                L.Get($"Open Uplay R1 Directory #{idx}", $"Abrir carpeta de Uplay R1 #{idx}"),
                                "File Explorer",
                                (_, _) => Diagnostics.OpenDirectoryInFileExplorer(directory)));
                        }
                        directory.GetUplayR2Components(out string old_api32, out string old_api64, out api32,
                            out api32_o, out api64, out api64_o, out config,
                            out log);
                        if (old_api32.FileExists() || old_api64.FileExists() || api32.FileExists() ||
                            api32_o.FileExists() || api64.FileExists()
                            || api64_o.FileExists() || config.FileExists() || log.FileExists())
                        {
                            int idx = ++r2;
                            _ = items.Add(new ContextMenuItem(
                                L.Get($"Open Uplay R2 Directory #{idx}", $"Abrir carpeta de Uplay R2 #{idx}"),
                                "File Explorer",
                                (_, _) => Diagnostics.OpenDirectoryInFileExplorer(directory)));
                        }
                    }
            }

            bool isCustomId = id.StartsWith("custom_", StringComparison.OrdinalIgnoreCase);
            if (id != "PL" && !isCustomId)
            {
                if (selection?.Platform is Platform.Steam || dlcParentSelection?.Platform is Platform.Steam)
                {
                    _ = items.Add(new ToolStripSeparator());
                    _ = items.Add(new ContextMenuItem(L.Get("Open SteamDB", "Abrir SteamDB"), "SteamDB",
                        (_, _) => Diagnostics.OpenUrlInInternetBrowser("https://steamdb.info/app/" + id)));
                }

                if (selection is not null)
                    switch (selection.Platform)
                    {
                        case Platform.Steam:
                            if (selection.Product is not null)
                                _ = items.Add(new ContextMenuItem(L.Get("Open Steam Store", "Abrir tienda de Steam"), "Steam Store",
                                    (_, _) => Diagnostics.OpenUrlInInternetBrowser(selection.Product)));
                            _ = items.Add(new ContextMenuItem(L.Get("Open Steam Community", "Abrir Comunidad de Steam"), ("Sub_" + id, selection.SubIcon),
                                "Steam Community",
                                (_, _) => Diagnostics.OpenUrlInInternetBrowser("https://steamcommunity.com/app/" +
                                                                               id)));
                            break;
                        case Platform.Epic:
                            _ = items.Add(new ToolStripSeparator());
                            _ = items.Add(new ContextMenuItem(L.Get("Open ScreamDB", "Abrir ScreamDB"), "ScreamDB",
                                (_, _) => Diagnostics.OpenUrlInInternetBrowser("https://scream-db.web.app/offers/" +
                                                                               id)));
                            if (selection.Product is not null)
                                _ = items.Add(new ContextMenuItem(L.Get("Open Epic Games Store", "Abrir Epic Games Store"), "Epic Games",
                                    (_, _) => Diagnostics.OpenUrlInInternetBrowser(selection.Product)));
                            break;
                        case Platform.Ubisoft:
                            _ = items.Add(new ToolStripSeparator());
                            _ = items.Add(new ContextMenuItem(L.Get("Open Ubisoft Store", "Abrir tienda de Ubisoft"), "Ubisoft Store",
                                (_, _) => Diagnostics.OpenUrlInInternetBrowser(
                                    "https://store.ubi.com/us/" +
                                    selection.Name.Replace(" ", "-").ToLowerInvariant())));
                            break;
                    }
            }

            if (selection?.Website is not null)
                _ = items.Add(new ContextMenuItem(L.Get("Open Official Website", "Abrir sitio web oficial"),
                    ("Web_" + id, IconGrabber.GetDomainFaviconUrl(selection.Website)),
                    (_, _) => Diagnostics.OpenUrlInInternetBrowser(selection.Website)));
            contextMenuStrip.Show(node.TreeView, location);
            contextMenuStrip.Refresh();
        });
}
