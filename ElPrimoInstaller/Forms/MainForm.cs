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
    private const string HelpButtonListPrefix = "\n    •  ";

    private static MainForm current;
    private static readonly object currentLock = new();

    private readonly ConcurrentDictionary<string, string> remainingDLCs = new();

    private readonly ConcurrentDictionary<string, string> remainingGames = new();

    private bool initialLoad = true;

    private List<(Platform platform, string id, string name)> programsToScan;

    private const int SteamCmdTimeoutMs = 16000;
    private const string DlcRefreshLogPrefix = "[DLCRefresh] ";

    private static readonly Font GamesHeaderFont = new(Control.DefaultFont, FontStyle.Bold);

    private CustomTreeView newGamesTreeView;
    private CustomTreeView installedGamesTreeView;
    private Label newGamesHeader;
    private Label installedGamesHeader;
    private TableLayoutPanel newGamesPanel;
    private TableLayoutPanel installedGamesPanel;
    private SplitContainer stackedGamesLayout;
    private Panel tabsHostPanel;
    private FlowLayoutPanel tabsStrip;
    private TabHeader newGamesTabHeader;
    private TabHeader installedGamesTabHeader;
    private Panel tabsContentPanel;
    private int selectedGamesTab;
    private TableLayoutPanel searchBarTable;
    private TextBox searchTextBox;
    private RoundedButton clearSearchButton;
    private string currentSearchQuery = string.Empty;

    private MainForm()
    {
        InitializeComponent();
        BuildGamesLayout();
        ApplyLocalization();
        ApplyGamesLayout(Program.GamesLayout);
        Text = Program.ApplicationName;
    }

    internal void UpdateSortOrder(bool sortByName)
    {
        newGamesTreeView.TreeViewNodeSorter = sortByName ? PlatformIdComparer.NodeText : PlatformIdComparer.NodeName;
        installedGamesTreeView.TreeViewNodeSorter = sortByName ? PlatformIdComparer.NodeText : PlatformIdComparer.NodeName;
    }

    private static CustomTreeView CreateGamesTreeView() => new()
    {
        BackColor = SystemColors.Control,
        BorderStyle = BorderStyle.None,
        CheckBoxes = true,
        Dock = DockStyle.Fill,
        DrawMode = TreeViewDrawMode.OwnerDrawAll,
        Enabled = false,
        FullRowSelect = true,
        TabIndex = 0,
        TreeViewNodeSorter = Program.SortByName ? PlatformIdComparer.NodeText : PlatformIdComparer.NodeName
    };

    private static TableLayoutPanel CreateGamesPanel(string headerText, CustomTreeView tree, out Label header)
    {
        header = new Label
        {
            AutoSize = false,
            Dock = DockStyle.Fill,
            Font = GamesHeaderFont,
            Padding = new Padding(4, 0, 0, 0),
            TabIndex = 0,
            TabStop = false,
            Text = headerText,
            TextAlign = ContentAlignment.MiddleLeft
        };
        TableLayoutPanel panel = new()
        {
            ColumnCount = 1,
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            RowCount = 2,
            TabIndex = 0
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 22F));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        panel.Controls.Add(header, 0, 0);
        panel.Controls.Add(tree, 0, 1);
        return panel;
    }

    private void BuildGamesLayout()
    {
        newGamesTreeView = CreateGamesTreeView();
        installedGamesTreeView = CreateGamesTreeView();
        newGamesPanel = CreateGamesPanel("New Games", newGamesTreeView, out newGamesHeader);
        installedGamesPanel = CreateGamesPanel("Installed Games", installedGamesTreeView, out installedGamesHeader);

        stackedGamesLayout = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            Panel1MinSize = 0,
            Panel2MinSize = 0,
            SplitterWidth = 6,
            TabStop = false
        };
        // Keep the stacked panes evenly split as the window resizes.
        stackedGamesLayout.Resize += (_, _) =>
        {
            if (stackedGamesLayout.Visible)
                CenterGamesSplitter();
        };
        tabsHostPanel = new Panel { Dock = DockStyle.Fill };
        tabsContentPanel = new Panel { Dock = DockStyle.Fill };
        tabsStrip = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 32,
            WrapContents = false,
            Padding = Padding.Empty,
            Margin = Padding.Empty
        };
        newGamesTabHeader = new TabHeader { Text = "New Games" };
        installedGamesTabHeader = new TabHeader { Text = "Installed Games" };
        newGamesTabHeader.Click += (_, _) => SelectGamesTab(0);
        installedGamesTabHeader.Click += (_, _) => SelectGamesTab(1);
        tabsStrip.Controls.Add(newGamesTabHeader);
        tabsStrip.Controls.Add(installedGamesTabHeader);
        tabsHostPanel.Controls.Add(tabsContentPanel);
        tabsHostPanel.Controls.Add(tabsStrip);

        searchTextBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 1, 4, 1),
            PlaceholderText = L.Get("Search games or DLCs (name or ID)...", "Buscar juegos o DLCs (nombre o ID)..."),
            TabIndex = 0
        };
        searchTextBox.TextChanged += OnSearchTextChanged;

        clearSearchButton = new RoundedButton
        {
            AutoSize = false,
            Size = new Size(26, 23),
            Margin = new Padding(0, 1, 0, 1),
            Text = "✕",
            Visible = false,
            TabIndex = 1
        };
        clearSearchButton.Click += (_, _) => searchTextBox.Clear();

        searchBarTable = new TableLayoutPanel
        {
            ColumnCount = 2,
            RowCount = 1,
            Dock = DockStyle.Top,
            Height = 29,
            Margin = Padding.Empty,
            Padding = new Padding(0, 1, 0, 4)
        };
        searchBarTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        searchBarTable.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        searchBarTable.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        searchBarTable.Controls.Add(searchTextBox, 0, 0);
        searchBarTable.Controls.Add(clearSearchButton, 1, 0);

        gamesHostPanel.Controls.Add(stackedGamesLayout);
        gamesHostPanel.Controls.Add(tabsHostPanel);
        gamesHostPanel.Controls.Add(searchBarTable);
        searchBarTable.SendToBack();
        noneFoundLabel.BringToFront();

        newGamesTreeView.AfterCheck += OnTreeViewNodeCheckedChanged;
        installedGamesTreeView.AfterCheck += OnTreeViewNodeCheckedChanged;
    }

    internal static bool MatchesSearchFilter(Selection selection, string query, out bool matchedViaDlc)
    {
        matchedViaDlc = false;
        if (selection is null)
            return false;
        if (string.IsNullOrWhiteSpace(query))
            return true;

        string trimmed = query.Trim();
        bool gameMatches =
            (selection.Name?.Contains(trimmed, StringComparison.OrdinalIgnoreCase) ?? false) ||
            (selection.Id?.Contains(trimmed, StringComparison.OrdinalIgnoreCase) ?? false);

        foreach (SelectionDLC dlc in selection.DLC)
        {
            if ((dlc.Name?.Contains(trimmed, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (dlc.Id?.Contains(trimmed, StringComparison.OrdinalIgnoreCase) ?? false))
            {
                matchedViaDlc = true;
                break;
            }
        }

        return gameMatches || matchedViaDlc;
    }

    private void OnSearchTextChanged(object sender, EventArgs e)
    {
        currentSearchQuery = searchTextBox.Text.Trim();
        clearSearchButton.Visible = currentSearchQuery.Length > 0;
        ApplySearchFilter();
    }

    internal void ApplySearchFilter()
    {
        newGamesTreeView.BeginUpdate();
        installedGamesTreeView.BeginUpdate();
        try
        {
            foreach (Selection selection in Selection.All.Keys)
            {
                if (MatchesSearchFilter(selection, currentSearchQuery, out bool matchedViaDlc))
                {
                    CustomTreeView target = GamesTreeViewFor(selection);
                    if (!ReferenceEquals(selection.TreeNode.TreeView, target))
                    {
                        selection.TreeNode.Remove();
                        _ = target.Nodes.Add(selection.TreeNode);
                    }

                    if (currentSearchQuery.Length > 0 && matchedViaDlc)
                        selection.TreeNode.Expand();
                }
                else
                {
                    selection.TreeNode.Remove();
                }
            }
        }
        finally
        {
            newGamesTreeView.EndUpdate();
            installedGamesTreeView.EndUpdate();
        }

        UpdateGamesLayoutTexts();
        InvalidateGameTrees();
    }

    internal void ApplyLocalization()
    {
        useSmokeApiLabel.Text = useSmokeApiToggle.Checked
            ? L.Get("Selected Unlocker: SmokeAPI", "Unlocker activo: SmokeAPI")
            : L.Get("Selected Unlocker: CreamAPI", "Unlocker activo: CreamAPI");
        allCheckBox.Text = L.Get("Select All", "Todo");
        settingsButton.Text = L.Get("Settings", "Ajustes");
        programsGroupBox.Text = L.Get("Programs && Games", "Programas y Juegos");
        uninstallButton.Text = L.Get("Uninstall Selected", "Desinstalar seleccionados");
        addFolderButton.Text = L.Get("Add Folder...", "Añadir carpeta...");
        scanButton.Text = L.Get("Rescan", "Reescanear");
        installButton.Text = L.Get("Generate and Install", "Generar e Instalar");
        romaniBrandBadge?.UpdateBadgeText();

        if (searchTextBox is not null)
        {
            searchTextBox.PlaceholderText = L.Get(
                "Search games or DLCs (name or ID)...",
                "Buscar juegos o DLCs (nombre o ID)...");
            NativeMethods.RefreshCueBanner(searchTextBox);
        }

        mainToolTip.SetToolTip(useSmokeAPIHelpButton, L.Get(
            "Learn more about the SmokeAPI and CreamAPI unlocker engines.",
            "Más información sobre los motores SmokeAPI y CreamAPI."));
        mainToolTip.SetToolTip(useSmokeApiToggle, L.Get(
            "Switch between SmokeAPI (on) and CreamAPI (off) unlocker engines for Steam and Paradox games.",
            "Alterna entre SmokeAPI (activado) y CreamAPI (desactivado) para juegos de Steam y Paradox."));
        mainToolTip.SetToolTip(settingsButton, L.Get("Open application settings.", "Abrir ajustes de la aplicación."));
        mainToolTip.SetToolTip(uninstallButton, L.Get(
            "Remove DLC unlockers from the selected games only.",
            "Desinstala los unlockers de DLC únicamente de los juegos seleccionados."));
        mainToolTip.SetToolTip(addFolderButton, L.Get(
            "Manually add a custom or portable game folder (or drag and drop folders onto the window).",
            "Añade manualmente una carpeta de juego (o arrastra carpetas directamente a la ventana)."));
        mainToolTip.SetToolTip(scanButton, L.Get(
            "Re-scan for installed games and refresh the DLC list from cache.",
            "Vuelve a escanear juegos instalados y actualiza la lista de DLCs."));
        mainToolTip.SetToolTip(installButton, L.Get(
            "Generate DLC unlocker configurations and install them into the selected games.",
            "Genera la configuración e instala los unlockers de DLC en los juegos seleccionados."));

        UpdateGamesLayoutTexts();
    }

    private void SelectGamesTab(int index)
    {
        selectedGamesTab = index;
        newGamesTabHeader.IsSelected = index == 0;
        installedGamesTabHeader.IsSelected = index == 1;
        newGamesPanel.Visible = index == 0;
        installedGamesPanel.Visible = index == 1;
    }

    /// <summary>Hosts the new-games and installed-games trees either in two stacked panes (with a splitter) or in two tabs.</summary>
    internal void ApplyGamesLayout(GamesLayout layout)
    {
        stackedGamesLayout.Panel1.Controls.Clear();
        stackedGamesLayout.Panel2.Controls.Clear();
        tabsContentPanel.Controls.Clear();

        bool stacked = layout is GamesLayout.Stacked;
        if (stacked)
        {
            stackedGamesLayout.Panel1.Controls.Add(newGamesPanel);
            stackedGamesLayout.Panel2.Controls.Add(installedGamesPanel);
            newGamesPanel.Visible = true;
            installedGamesPanel.Visible = true;
        }
        else
        {
            tabsContentPanel.Controls.Add(newGamesPanel);
            tabsContentPanel.Controls.Add(installedGamesPanel);
            SelectGamesTab(selectedGamesTab);
        }

        newGamesHeader.Visible = stacked;
        installedGamesHeader.Visible = stacked;
        newGamesPanel.RowStyles[0].Height = stacked ? 22F : 0F;
        installedGamesPanel.RowStyles[0].Height = stacked ? 22F : 0F;
        stackedGamesLayout.Visible = stacked;
        tabsHostPanel.Visible = !stacked;
        newGamesTreeView.Invalidate();
        installedGamesTreeView.Invalidate();

        if (stacked)
            CenterGamesSplitter();

        UpdateGamesLayoutTexts();
    }

    private void CenterGamesSplitter()
    {
        try
        {
            if (stackedGamesLayout.Height <= stackedGamesLayout.SplitterWidth)
                return;
            stackedGamesLayout.SplitterDistance = Math.Max(stackedGamesLayout.Panel1MinSize,
                (stackedGamesLayout.Height - stackedGamesLayout.SplitterWidth) / 2);
        }
        catch (InvalidOperationException)
        {
            // The split container is not laid out yet; it will be centered once shown.
        }
    }

    private void UpdateGamesLayoutTexts()
    {
        int totalNew = Selection.All.Keys.Count(s => s.InstalledUnlocker == InstalledUnlocker.None);
        int totalInstalled = Selection.All.Count - totalNew;
        bool filtered = !string.IsNullOrWhiteSpace(currentSearchQuery);
        int visibleNew = newGamesTreeView?.Nodes.Count ?? totalNew;
        int visibleInstalled = installedGamesTreeView?.Nodes.Count ?? totalInstalled;

        string newLabel = L.Get("New Games", "Juegos nuevos");
        string installedLabel = L.Get("Installed Games", "Juegos instalados");
        string newText = filtered ? $"{newLabel} ({visibleNew}/{totalNew})" : $"{newLabel} ({totalNew})";
        string installedText = filtered ? $"{installedLabel} ({visibleInstalled}/{totalInstalled})" : $"{installedLabel} ({totalInstalled})";

        newGamesHeader.Text = newText;
        installedGamesHeader.Text = installedText;
        newGamesTabHeader.Text = newText;
        installedGamesTabHeader.Text = installedText;
        newGamesTabHeader.Width = TextRenderer.MeasureText(newText, newGamesTabHeader.Font).Width + 32;
        installedGamesTabHeader.Width = TextRenderer.MeasureText(installedText, installedGamesTabHeader.Font).Width + 32;
        newGamesTabHeader.Invalidate();
        installedGamesTabHeader.Invalidate();
    }

    private CustomTreeView GamesTreeViewFor(Selection selection)
        => selection.InstalledUnlocker != InstalledUnlocker.None ? installedGamesTreeView : newGamesTreeView;

    /// <summary>Adds (or moves) a selection's root node into the tree matching its installed/cached state.</summary>
    private void AddSelectionNode(Selection selection)
    {
        if (!string.IsNullOrWhiteSpace(currentSearchQuery) &&
            !MatchesSearchFilter(selection, currentSearchQuery, out _))
        {
            selection.TreeNode.Remove();
            return;
        }

        CustomTreeView target = GamesTreeViewFor(selection);
        if (!ReferenceEquals(selection.TreeNode.TreeView, target))
        {
            selection.TreeNode.Remove();
            _ = target.Nodes.Add(selection.TreeNode);
        }
    }

    private IEnumerable<TreeNode> EnumerateAllTreeNodes()
        => EnumerateTreeNodes(newGamesTreeView.Nodes).Concat(EnumerateTreeNodes(installedGamesTreeView.Nodes));

    private void InvalidateGameTrees()
    {
        newGamesTreeView.Invalidate();
        installedGamesTreeView.Invalidate();
    }

    private void SetGameTreesEnabled(bool enabled)
    {
        newGamesTreeView.Enabled = enabled;
        installedGamesTreeView.Enabled = enabled;
    }

    private void ClearGameTrees()
    {
        newGamesTreeView.Nodes.Clear();
        installedGamesTreeView.Nodes.Clear();
    }

    internal static MainForm Current
    {
        get
        {
            lock (currentLock)
            {
                if (current is null || current.Disposing || current.IsDisposed)
                {
                    current = new MainForm();
                }
                return current;
            }
        }
    }

    private static void UpdateRemaining(Label label, ConcurrentDictionary<string, string> list, string descriptorEn, string descriptorEs)
        => label.Text = list.IsEmpty
            ? ""
            : L.Get(
                  $"Remaining {descriptorEn} ({list.Count}): ",
                  $"Pendientes ({descriptorEs}: {list.Count}): ")
              + string.Join(", ", list.Values).Replace("&", "&&");

    private void UpdateRemainingGames() => UpdateRemaining(progressLabelGames, remainingGames, "games", "juegos");

    private void AddToRemainingGames(string gameName)
    {
        if (Program.Canceled)
            return;
        Invoke(delegate
        {
            if (Program.Canceled)
                return;
            remainingGames[gameName] = gameName;
            UpdateRemainingGames();
        });
    }

    private void RemoveFromRemainingGames(string gameName)
    {
        if (Program.Canceled)
            return;
        Invoke(delegate
        {
            if (Program.Canceled)
                return;
            _ = remainingGames.Remove(gameName, out _);
            UpdateRemainingGames();
        });
    }

    private void UpdateRemainingDLCs() => UpdateRemaining(progressLabelDLCs, remainingDLCs, "DLCs", "DLCs");

    private void AddToRemainingDLCs(string dlcId)
    {
        if (Program.Canceled)
            return;
        Invoke(delegate
        {
            if (Program.Canceled)
                return;
            remainingDLCs[dlcId] = dlcId;
            UpdateRemainingDLCs();
        });
    }

    private void RemoveFromRemainingDLCs(string dlcId)
    {
        if (Program.Canceled)
            return;
        Invoke(delegate
        {
            if (Program.Canceled)
                return;
            _ = remainingDLCs.Remove(dlcId, out _);
            UpdateRemainingDLCs();
        });
    }

    private async void OnLoad(bool forceScan = false, bool forceProvideChoices = false)
    {
        try
        {
            Program.Canceled = false;
            useSmokeApiToggle.Enabled = false;
            useSmokeAPIHelpButton.Enabled = false;
            scanButton.Enabled = false;
            noneFoundLabel.Visible = false;
            allCheckBox.Enabled = false;
            installButton.Enabled = false;
            uninstallButton.Enabled = installButton.Enabled;
            SetGameTreesEnabled(false);
            progressLabel.Text = L.Get(
                "Waiting for user to select which programs/games to scan . . .",
                "Esperando selección de programas/juegos a escanear . . .");
            ShowProgressBar();
            await ProgramData.Setup(this);
            ProgramData.ClearLog();
            ProgramData.Log.Info($"[Scan] ElPrimoInstaller {Program.Version} — scan started at {DateTime.Now:yyyy-MM-dd HH:mm:ss}", LogDestination.Scan);
        bool scan = forceScan;
        // On initial launch, if the user has games with installed DLC unlockers or custom games, don't re-display the scan window.
        bool skipScanDialog = initialLoad && programsToScan is null &&
                              (ProgramData.ReadInstalledGames() is { Count: > 0 } ||
                               ProgramData.ReadCustomGames() is { Count: > 0 });
        initialLoad = false;
        if (skipScanDialog)
        {
            ProgramData.Log.Info("[Scan] Found previously installed DLC unlockers; skipping scan window on initial launch", LogDestination.Scan);
            progressLabel.Text = L.Get(
                "Loading previously installed DLC unlockers from last session...",
                "Cargando unlockers de DLC instalados en la sesión anterior...");
        }
        if (!scan && (programsToScan is null || programsToScan.Count < 1 || forceProvideChoices) && !skipScanDialog)
        {
            Stopwatch selectionTimer = Stopwatch.StartNew();
            List<(Platform platform, string id, string name, bool alreadySelected)> gameChoices = new();
            if (ParadoxLauncher.InstallPath.DirectoryExists())
                gameChoices.Add((Platform.Paradox, "PL", "Paradox Launcher",
                    programsToScan is not null &&
                    programsToScan.Any(p => p.platform is Platform.Paradox && p.id == "PL")));
            if (SteamLibrary.InstallPath.DirectoryExists())
                foreach ((string appId, string name, string _, int _, string _) in
                         (await SteamLibrary.GetGames()).Where(g
                             => !Program.IsGameBlocked(g.name, g.gameDirectory)))
                    gameChoices.Add((Platform.Steam, appId, name,
                        programsToScan is not null &&
                        programsToScan.Any(p => p.platform is Platform.Steam && p.id == appId)));
            if (EpicLibrary.EpicManifestsPath.DirectoryExists() || HeroicLibrary.HeroicLibraryPath.FileExists())
                gameChoices.AddRange((await EpicLibrary.GetGames())
                    .Where(m => !Program.IsGameBlocked(m.DisplayName, m.InstallLocation)).Select(manifest
                        => (Platform.Epic, manifest.CatalogNamespace, manifest.DisplayName,
                            programsToScan is not null && programsToScan.Any(p =>
                                p.platform is Platform.Epic && p.id == manifest.CatalogNamespace))));
            foreach ((string gameId, string name, string _) in (await UbisoftLibrary.GetGames()).Where(g =>
                         !Program.IsGameBlocked(g.name, g.gameDirectory)))
                gameChoices.Add((Platform.Ubisoft, gameId, name,
                    programsToScan is not null &&
                    programsToScan.Any(p => p.platform is Platform.Ubisoft && p.id == gameId)));
            selectionTimer.Stop();
            ProgramData.Log.Info($"[Total] Total time spent detecting games and libraries: {(selectionTimer.Elapsed.TotalSeconds >= 60 ? $"{selectionTimer.Elapsed.TotalSeconds / 60:F1} minutes" : $"{selectionTimer.Elapsed.TotalSeconds:F3}s")}", LogDestination.Scan);
            if (gameChoices.Count > 0)
            {
                using ScanDialog form = new(this);
                DialogResult selectResult = form.QueryUser(
                    L.Get("Choose which programs and/or games to scan:", "Elige qué programas y/o juegos escanear:"),
                    gameChoices,
                    out List<(Platform platform, string id, string name)> choices);
                scan = selectResult == DialogResult.OK && choices is not null && choices.Count > 0;

                string retry = L.Get(
                    "\n\nPress the \"Rescan\" button to re-choose.",
                    "\n\nPulsa \"Reescanear\" para volver a elegir.");
                if (scan)
                {
                    programsToScan = choices;
                    noneFoundLabel.Text = L.Get(
                        "None of the chosen programs nor games were applicable!",
                        "¡Ninguno de los programas o juegos elegidos es compatible!") + retry;
                }
                else
                    noneFoundLabel.Text = L.Get(
                        "You didn't choose any programs nor games!",
                        "¡No seleccionaste ningún programa ni juego!") + retry;
            }
            else
                noneFoundLabel.Text = L.Get(
                    "No applicable programs nor games were found on your computer!",
                    "¡No se encontraron programas ni juegos compatibles en tu equipo!");
        }

        if (scan)
        {
            bool setup = true;
            int maxProgress = 0;
            int curProgress = 0;
            Progress<int> progress = new();
            IProgress<int> iProgress = progress;
            progress.ProgressChanged += (_, _progress) =>
            {
                if (Program.Canceled)
                    return;
                if (_progress < 0 || _progress > maxProgress)
                    maxProgress = -_progress;
                else
                    curProgress = _progress;
                int p = Math.Max(Math.Min((int)((float)curProgress / maxProgress * 100), 100), 0);
                progressLabel.Text =
                    setup
                        ? L.Get($"Setting up SteamCMD . . . {p}%", $"Configurando SteamCMD . . . {p}%")
                        : L.Get(
                            $"Gathering and caching your applicable games and their DLCs . . . {p}%",
                            $"Recopilando y guardando en caché tus juegos y sus DLCs . . . {p}%");
                progressBar.Value = p;
            };
            if (SteamLibrary.InstallPath.DirectoryExists() && programsToScan is not null &&
                programsToScan.Any(c => c.platform is Platform.Steam))
            {
                progressLabel.Text = L.Get("Setting up SteamCMD . . . ", "Configurando SteamCMD . . . ");
                if (!await SteamCMD.Setup(iProgress))
                {
                    HideProgressBar();
                    OnLoad(forceScan, true);
                    return;
                }
            }

            setup = false;
            progressLabel.Text = L.Get(
                "Gathering and caching your applicable games and their DLCs . . . ",
                "Recopilando y guardando en caché tus juegos y sus DLCs . . . ");
            Selection.ValidateAll(programsToScan);
            foreach (Selection selection in Selection.All.Keys)
                selection.TreeNode.Remove();
            await GetApplicablePrograms(iProgress);
            await SteamCMD.Cleanup();
        }

        if (!scan)
        {
            int loadSteps = 0;
            int loadStep = 0;
            Progress<int> loadProgress = new();
            loadProgress.ProgressChanged += (_, p) =>
            {
                if (p < 0) loadSteps = -p;
                else loadStep = p;
                int pc = loadSteps > 0 ? (int)((float)loadStep / loadSteps * 100) : 0;
                progressBar.Value = Math.Max(0, Math.Min(pc, 100));
                progressLabel.Text = L.Get(
                    $"Loading games and DLCs from cached data... {pc}%",
                    $"Cargando juegos y DLCs desde la caché... {pc}%");
            };
            IProgress<int> loadReporter = loadProgress;
            loadReporter.Report(-4);

            LoadSelections();
            loadReporter.Report(1);

            await LoadSavedInstalledGames();
            await LoadCustomGames();
            loadReporter.Report(2);

            SyncInstallerConfigs();
            loadReporter.Report(3);
        }
        else
        {
            LoadSelections();
            await LoadSavedInstalledGames();
            await LoadCustomGames();
            SyncInstallerConfigs();
        }
        if (!scan && Selection.All.Keys.Any(s => s.InstalledUnlocker != InstalledUnlocker.None))
            RefreshNewDLCsForInstalledGames();

        // Route games into the new-games and installed-games trees and clear the automatic selection on
        // installed/cached root games so they are not needlessly regenerated or reinstalled (DLC selection
        // states are intentionally left untouched).
        DeselectInstalledSelections();

        HideProgressBar();
            bool hasGames = !Selection.All.IsEmpty;
            SetGameTreesEnabled(hasGames);
            allCheckBox.Enabled = hasGames;
            noneFoundLabel.Visible = !hasGames;
            installButton.Enabled = Selection.AllEnabled.Any();
            uninstallButton.Enabled = installButton.Enabled;
            scanButton.Enabled = true;
            useSmokeApiToggle.Enabled = true;
            useSmokeAPIHelpButton.Enabled = true;
        }
        catch (Exception ex)
        {
            ProgramData.Log.Error("MainForm OnLoad failed", ex);
            // Show error and clean up
            ex.HandleException(this);
            HideProgressBar();
            scanButton.Enabled = true;
            useSmokeApiToggle.Enabled = true;
            useSmokeAPIHelpButton.Enabled = true;
        }
    }

    /// <summary>
    /// Separates primary/root games into the new-games and installed-games trees and clears the automatic
    /// selection on those that are already installed or cached so they are not needlessly regenerated or
    /// reinstalled. Only the root game's check state is changed; DLC selection states are intentionally left
    /// untouched (programmatic check changes do not cascade, and the DLC nodes are never synced). Users can still
    /// re-check a game to process it explicitly.
    /// </summary>
    private void DeselectInstalledSelections()
    {
        bool anyChanged = false;
        foreach (Selection selection in Selection.All.Keys)
        {
            AddSelectionNode(selection);
            // Leave genuinely new selections and already-unchecked games alone.
            if (selection.InstalledUnlocker == InstalledUnlocker.None || !selection.Enabled)
                continue;
            selection.Enabled = false;
            anyChanged = true;
        }

        UpdateGamesLayoutTexts();

        if (!anyChanged)
            return;

        // Keep the "Select All" checkbox in sync without invoking OnAllCheckBoxChanged (which would re-enable selections).
        allCheckBox.CheckedChanged -= OnAllCheckBoxChanged;
        allCheckBox.Checked = EnumerateAllTreeNodes()
            .All(node => node.Text == "Unknown" || node.Checked);
        allCheckBox.CheckedChanged += OnAllCheckBoxChanged;
        InvalidateGameTrees();
    }

    private void OnTreeViewNodeCheckedChanged(object sender, TreeViewEventArgs e)
    {
        if (e.Action == TreeViewAction.Unknown)
            return;
        TreeNode node = e.Node;
        if (node is null)
            return;
        SyncNodeAncestors(node);
        SyncNodeDescendants(node);
        allCheckBox.CheckedChanged -= OnAllCheckBoxChanged;
        allCheckBox.Checked = EnumerateAllTreeNodes()
            .All(node => node.Text == "Unknown" || node.Checked);
        allCheckBox.CheckedChanged += OnAllCheckBoxChanged;
        installButton.Enabled = Selection.AllEnabled.Any();
        uninstallButton.Enabled = installButton.Enabled;
    }

    private static void SyncNodeAncestors(TreeNode node)
    {
        TreeNode parentNode = node.Parent;
        if (parentNode is null)
            return;
        parentNode.Checked = parentNode.Nodes.Cast<TreeNode>().Any(childNode => childNode.Checked);
        SyncNodeAncestors(parentNode);
    }

    private static void SyncNodeDescendants(TreeNode node)
    {
        foreach (TreeNode childNode in node.Nodes)
        {
            if (childNode.Text == "Unknown")
                continue;
            childNode.Checked = node.Checked;
            SyncNodeDescendants(childNode);
        }
    }

    private static IEnumerable<TreeNode> EnumerateTreeNodes(TreeNodeCollection nodeCollection)
    {
        foreach (TreeNode rootNode in nodeCollection)
        {
            yield return rootNode;
            foreach (TreeNode childNode in EnumerateTreeNodes(rootNode.Nodes))
                yield return childNode;
        }
    }

    private void ShowProgressBar()
    {
        progressBar.Value = 0;
        progressLabelGames.Text = "Loading . . . ";
        progressLabel.Visible = true;
        progressLabelGames.Text = "";
        progressLabelGames.Visible = true;
        progressLabelDLCs.Text = "";
        progressLabelDLCs.Visible = true;
        progressBar.Visible = true;
        progressTable.Visible = true;
    }

    private void HideProgressBar()
    {
        progressBar.Value = 100;
        progressLabel.Visible = false;
        progressLabelGames.Visible = false;
        progressLabelDLCs.Visible = false;
        progressBar.Visible = false;
        progressTable.Visible = false;
    }

    private void OnLoad(object sender, EventArgs _)
    {
        bool retry = true;
        while (retry)
        {
            try
            {
                HideProgressBar();
                OnLoad(forceProvideChoices: true);
                retry = false;
            }
            catch (Exception e)
            {
                retry = e.HandleException(this);
                if (!retry)
                    Close();
            }
        }
    }

    private void OnAccept(bool uninstall = false)
    {
        if (Selection.All.IsEmpty || !uninstall && ParadoxLauncher.DlcDialog(this))
            return;
        Hide();
        InstallForm form = new(uninstall);
        form.InheritLocation(this);
        form.FormClosing += (_, _) =>
        {
            if (form.Reselecting)
            {
                InheritLocation(form);
                Show();
#if DEBUG
                DebugForm.Current.Open(this);
#endif
                OnLoad();
            }
            else
                Close();
        };
        form.Show();
        Hide();
#if DEBUG
        DebugForm.Current.Open(form);
#endif
    }

    private void OnInstall(object sender, EventArgs e) => OnAccept();

    private void OnUninstall(object sender, EventArgs e) => OnAccept(true);

    private void OnScan(object sender, EventArgs e) => OnLoad(forceProvideChoices: true);

    private void OnAllCheckBoxChanged(object sender, EventArgs e)
    {
        bool shouldEnable = Selection.All.Keys.Any(s => !s.Enabled);
        foreach (Selection selection in Selection.All.Keys.Where(s => s.Enabled != shouldEnable))
        {
            selection.Enabled = shouldEnable;
            OnTreeViewNodeCheckedChanged("OnAllCheckBoxChanged", new(selection.TreeNode, TreeViewAction.ByMouse));
        }

        allCheckBox.CheckedChanged -= OnAllCheckBoxChanged;
        allCheckBox.Checked = shouldEnable;
        allCheckBox.CheckedChanged += OnAllCheckBoxChanged;
    }

    internal void InvalidateGameList() => InvalidateGameTrees();

    internal void OnProxyChanged()
    {
        InvalidateGameTrees();
    }

    /// <summary>Re-applies the global proxying default to games that have no explicit per-game proxy preference.</summary>
    internal void ApplyProxyDefaults()
    {
        foreach (Selection selection in Selection.All.Keys)
            selection.ApplyProxyDefault();
        InvalidateGameTrees();
    }

    internal void OnExtraProtectionChanged()
    {
        InvalidateGameTrees();
    }

    private void OnUseSmokeApiToggleChanged(object sender, EventArgs e)
    {
        Program.UseSmokeAPI = useSmokeApiToggle.Checked;
        useSmokeApiLabel.Text = useSmokeApiToggle.Checked
            ? L.Get("Selected Unlocker: SmokeAPI", "Unlocker activo: SmokeAPI")
            : L.Get("Selected Unlocker: CreamAPI", "Unlocker activo: CreamAPI");
        foreach (Selection selection in Selection.All.Keys)
            selection.ResetProxyDefaultCache();
        ProgramData.SaveSettings(Program.AppSettings);
        InvalidateGameTrees();
    }

    private async void OnAddFolderClick(object sender, EventArgs e)
    {
        using FolderBrowserDialog dialog = new()
        {
            Description = L.Get("Select a game root folder", "Selecciona la carpeta raíz del juego"),
            UseDescriptionForTitle = true,
            ShowNewFolderButton = false
        };
        if (dialog.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(dialog.SelectedPath))
            await AddCustomGameFoldersAsync([dialog.SelectedPath]);
    }

    private void OnFormDragEnter(object sender, DragEventArgs e)
    {
        if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true &&
            e.Data.GetData(DataFormats.FileDrop) is string[] paths &&
            paths.Any(p => Directory.Exists(p) || File.Exists(p)))
            e.Effect = DragDropEffects.Copy;
        else
            e.Effect = DragDropEffects.None;
    }

    private async void OnFormDragDrop(object sender, DragEventArgs e)
    {
        if (e.Data?.GetData(DataFormats.FileDrop) is not string[] rawPaths || rawPaths.Length == 0)
            return;

        List<string> folders = [];
        foreach (string rawPath in rawPaths)
        {
            if (Directory.Exists(rawPath))
                folders.Add(rawPath);
            else if (File.Exists(rawPath) && Path.GetDirectoryName(rawPath) is { } parentDir)
                folders.Add(parentDir);
        }

        if (folders.Count > 0)
            await AddCustomGameFoldersAsync(folders.Distinct(System.StringComparer.OrdinalIgnoreCase));
    }

    private async Task AddCustomGameFoldersAsync(IEnumerable<string> directories)
    {
        int added = 0;
        List<string> unsupported = [];
        foreach (string dir in directories)
        {
            DetectedCustomGame detected = await CustomGameDetector.DetectAsync(dir);
            if (detected is null)
            {
                unsupported.Add(dir);
                continue;
            }

            ProgramData.UpsertCustomGame(new CustomGameRecord
            {
                Platform = detected.Platform,
                Id = detected.Id,
                Name = detected.Name,
                RootDirectory = detected.RootDirectory
            });

            Selection selection = await AddOrUpdateCustomGameSelectionAsync(detected);
            if (selection is not null)
            {
                selection.Enabled = true;
                AddSelectionNode(selection);
                added++;
            }
        }

        if (added > 0)
        {
            SyncInstallerConfigs();
            PersistInstalledGames();
            bool hasGames = !Selection.All.IsEmpty;
            SetGameTreesEnabled(hasGames);
            allCheckBox.Enabled = hasGames;
            noneFoundLabel.Visible = !hasGames;
            installButton.Enabled = Selection.AllEnabled.Any();
            uninstallButton.Enabled = installButton.Enabled;
            UpdateGamesLayoutTexts();
            InvalidateGameTrees();
        }

        if (unsupported.Count > 0)
        {
            using DialogForm dialog = new(this);
            _ = dialog.Show(SystemIcons.Warning,
                L.Get(
                    "No supported Steam, Epic (EOS), or Ubisoft SDK DLLs were found in:\n\n",
                    "No se encontraron DLLs compatibles de Steam, Epic (EOS) o Ubisoft en:\n\n") +
                string.Join("\n", unsupported),
                acceptButtonText: "OK",
                customFormText: L.Get("Unsupported Folder", "Carpeta no compatible"));
        }
    }

    private void OnUseSmokeAPIHelpButtonClicked(object sender, EventArgs e)
    {
        using DialogForm form = new(this);
        string body = L.IsSpanish
            ? "Este interruptor cambia qué motor de desbloqueo se instala en los juegos de Steam.\n\n"
              + "SmokeAPI (recomendado)\n"
              + "- Funciona automáticamente desbloqueando todos los DLCs del juego.\n"
              + "- Usa SmokeAPI.config.json para bloquear o forzar DLCs concretos.\n"
              + "- También puede emular objetos de inventario de Steam.\n\n"
              + "CreamAPI\n"
              + "- Usa un archivo cream_api.ini con la lista exacta de IDs de cada DLC.\n"
              + "- Incluye la opción \"Protección extra\" para juegos que verifican la DLL de SteamAPI.\n\n"
              + "Si algún juego no arranca con SmokeAPI, cambia este interruptor a CreamAPI y pulsa \"Generar e Instalar\" de nuevo."
            : "Changing this toggle will change which DLC unlocker is actively deployed for Steam games.\n\n"
              + "CreamAPI\n"
              + "- Uses a cream_api.ini config file that lists each DLC to unlock by its app ID.\n"
              + "- Has an Extra Protection setting that can be used if the game has SteamAPI DLL verification\n\n"
              + "SmokeAPI\n"
              + "- Designed to work without a config file and automatically unlocks all DLCs for a game.\n"
              + "- Has an optional SmokeAPI.config.json to override which DLCs are locked or unlocked.\n"
              + "- Can spoof Steam inventory items\n\n"
              + "If some games don't launch with SmokeAPI enabled, try toggling this setting to CreamAPI then Generate and Install again.";

        _ = form.Show(SystemIcons.Information, body, customFormText: L.Get("SmokeAPI vs CreamAPI", "SmokeAPI vs CreamAPI"));
    }

    private void programsGroupBox_Enter(object sender, EventArgs e) { }

    private void OnSettingsButtonClick(object sender, EventArgs e)
    {
        SettingsForm.Show(this);
        if (ProgramData.CacheCleared)
        {
            ProgramData.CacheCleared = false;
            ClearGameTrees();
            Selection.All.Clear();
            programsToScan = null;
            OnLoad(forceProvideChoices: true);
        }
        else if (ProgramData.ProfileImported)
        {
            ProgramData.ProfileImported = false;
            useSmokeApiToggle.Checked = Program.UseSmokeAPI;
            ApplyLocalization();
            ApplyGamesLayout(Program.GamesLayout);
            UpdateSortOrder(Program.SortByName);
            ClearGameTrees();
            Selection.All.Clear();
            OnLoad();
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        ThemeManager.Apply(this);
        if (stackedGamesLayout.Visible)
            CenterGamesSplitter();
        if (useSmokeApiToggle is not null)
        {
            useSmokeApiToggle.Checked = Program.UseSmokeAPI;
            useSmokeApiLabel.Text = Program.UseSmokeAPI
                ? L.Get("Selected Unlocker: SmokeAPI", "Unlocker activo: SmokeAPI")
                : L.Get("Selected Unlocker: CreamAPI", "Unlocker activo: CreamAPI");
        }
    }
}
