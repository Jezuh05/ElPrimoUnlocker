using System;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using ElPrimoInstaller.Components;
using ElPrimoInstaller.Platforms.Steam;
using ElPrimoInstaller.Utility;

namespace ElPrimoInstaller.Forms;

internal sealed partial class SettingsForm : CustomForm
{
    private bool wasDarkModeEnabled;
    private bool wasSortByName;
    private bool wasEnableProxyByDefault;
    private GamesLayout wasGamesLayout;
    private AppLanguage wasLanguage;

    private SettingsForm()
    {
        InitializeComponent();
        ApplyLocalization();
    }

    internal static void Show(Form owner)
    {
        using SettingsForm form = new();
        form.Owner = owner;
        form.StartPosition = FormStartPosition.CenterParent;
        form.LoadSettings();
        _ = form.ShowDialog(owner);
    }

    private void ApplyLocalization()
    {
        Text = L.Get("Settings", "Ajustes");
        appearanceGroup.Text = L.Get("Appearance", "Apariencia");
        darkModeCheckBox.Text = L.Get("Enable dark theme", "Activar modo oscuro");
        languageLabel.Text = L.Get("Language", "Idioma");

        int langIdx = languageComboBox.SelectedIndex;
        languageComboBox.Items.Clear();
        languageComboBox.Items.AddRange([
            L.Get("Auto (System)", "Automático (Sistema)"),
            "English",
            "Español"
        ]);
        if (langIdx >= 0 && langIdx < languageComboBox.Items.Count)
            languageComboBox.SelectedIndex = langIdx;

        gameManagementGroup.Text = L.Get("Game Management", "Gestión de Juegos");
        blockedGamesCheckBox.Text = L.Get("Block games with known anti-cheat", "Bloquear juegos con anti-cheat conocido");
        sortByNameCheckBox.Text = L.Get("Sort game list by name", "Ordenar lista de juegos por nombre");
        enableProxyByDefaultCheckBox.Text = L.Get("Enable proxying by default", "Activar modo proxy por defecto");

        smokeApiGroup.Text = "SmokeAPI";
        defaultAppStatusLabel.Text = L.Get("Default app status for new DLC", "Estado por defecto para nuevos DLC");

        updatesGroup.Text = L.Get("Updates", "Actualizaciones");
        preReleaseCheckBox.Text = L.Get("Check for pre-release (CI) updates", "Buscar versiones preliminares (CI)");
        checkForUpdatesButton.Text = L.Get("Check For Updates", "Buscar actualizaciones");

        maintenanceGroup.Text = L.Get("Maintenance & Profile", "Mantenimiento y Perfil");
        clearCacheButton.Text = L.Get("Clear Cached Data", "Limpiar caché");
        reconfigureSteamCMDButton.Text = L.Get("Reconfigure SteamCMD", "Reconfigurar SteamCMD");
        openLogDirButton.Text = L.Get("Open Log Directory", "Abrir carpeta de logs");
        exportProfileButton.Text = L.Get("Export Profile...", "Exportar perfil...");
        importProfileButton.Text = L.Get("Import Profile...", "Importar perfil...");

        gamesLayoutGroup.Text = L.Get("Games List", "Vista de Juegos");
        gamesLayoutLabel.Text = L.Get("New && installed games shown as", "Mostrar juegos nuevos e instalados en");

        int layoutIdx = gamesLayoutComboBox.SelectedIndex;
        gamesLayoutComboBox.Items.Clear();
        gamesLayoutComboBox.Items.AddRange([
            L.Get("Stacked panes", "Paneles apilados"),
            L.Get("Tabs", "Pestañas")
        ]);
        if (layoutIdx >= 0 && layoutIdx < gamesLayoutComboBox.Items.Count)
            gamesLayoutComboBox.SelectedIndex = layoutIdx;

        saveButton.Text = L.Get("Save", "Guardar");
        cancelButton.Text = L.Get("Cancel", "Cancelar");
        settingsBrandBadge?.UpdateBadgeText();

        SettingsToolTip.SetToolTip(darkModeCheckBox, L.Get(
            "Switches the application between light and dark color themes.",
            "Cambia el aspecto de la aplicación entre el tema claro y el modo oscuro."));
        SettingsToolTip.SetToolTip(languageComboBox, L.Get(
            "Choose the application display language.",
            "Elige el idioma en el que se muestra la aplicación."));
        SettingsToolTip.SetToolTip(blockedGamesCheckBox, L.Get(
            "Prevents the program from displaying or modifying games protected by anti-cheat software (e.g. Easy Anti-Cheat, BattlEye). Disable at your own risk.",
            "Evita mostrar o modificar juegos protegidos con anti-cheat (como Easy Anti-Cheat o BattlEye). Desactívalo bajo tu propia responsabilidad."));
        SettingsToolTip.SetToolTip(sortByNameCheckBox, L.Get(
            "When enabled, games in the main list are sorted alphabetically by name. When disabled, games appear in their default platform order.",
            "Si está activado, ordena los juegos alfabéticamente por nombre; si se desactiva, aparecen en el orden por defecto de cada plataforma."));
        SettingsToolTip.SetToolTip(enableProxyByDefaultCheckBox, L.Get(
            "When enabled, proxying is turned on by default for applicable games and compatible unlockers. Existing per-game proxy settings are preserved.",
            "Activa el modo Proxy por defecto en los juegos nuevos compatibles (respeta la configuración individual que ya tuvieras en cada juego)."));
        SettingsToolTip.SetToolTip(defaultAppStatusComboBox, L.Get(
            "Sets the default_app_status in SmokeAPI.config.json. \"unlocked\" enables all DLC by default, \"locked\" disables them, \"original\" leaves them as-is.",
            "Define default_app_status en SmokeAPI.config.json: \"unlocked\" activa todos los DLC por defecto, \"locked\" los bloquea y \"original\" deja el estado original."));
        SettingsToolTip.SetToolTip(clearCacheButton, L.Get(
            "Deletes all cached game data, forcing a fresh scan on the next launch. Settings are preserved.",
            "Elimina los datos de juegos en caché y fuerza un escaneo limpio. Tus ajustes se conservan."));
        SettingsToolTip.SetToolTip(reconfigureSteamCMDButton, L.Get(
            "Removes the existing SteamCMD installation. It will be re-downloaded automatically if needed.",
            "Elimina la instalación local de respaldo de SteamCMD y la vuelve a descargar limpia."));
        SettingsToolTip.SetToolTip(openLogDirButton, L.Get(
            "Opens the logs directory in File Explorer.",
            "Abre la carpeta de registros (logs) en el Explorador de archivos."));
        SettingsToolTip.SetToolTip(exportProfileButton, L.Get(
            "Exports your settings, installed games, proxy preferences, and custom folders to a JSON backup file.",
            "Exporta tus ajustes, juegos instalados, opciones de proxy y carpetas manuales a un archivo JSON de copia de seguridad."));
        SettingsToolTip.SetToolTip(importProfileButton, L.Get(
            "Restores settings, installed games, proxy preferences, and custom folders from a JSON backup file.",
            "Restaura tus ajustes, juegos instalados, opciones de proxy y carpetas manuales desde un archivo JSON."));
        SettingsToolTip.SetToolTip(gamesLayoutComboBox, L.Get(
            "Choose whether new and installed games are shown as two stacked panes (with a splitter) or as two tabs.",
            "Elige si los juegos nuevos e instalados se muestran en dos paneles divididos o en dos pestañas."));
        SettingsToolTip.SetToolTip(saveButton, L.Get("Save settings and apply changes.", "Guardar ajustes y aplicar cambios."));
        SettingsToolTip.SetToolTip(cancelButton, L.Get("Close without saving changes.", "Cerrar sin guardar los cambios."));
    }

    private void LoadSettings()
    {
        ApplyLocalization();
        darkModeCheckBox.Checked = Program.DarkModeEnabled;
        languageComboBox.SelectedIndex = (int)Program.Language;
        blockedGamesCheckBox.Checked = Program.BlockProtectedGames;
        sortByNameCheckBox.Checked = Program.SortByName;
        enableProxyByDefaultCheckBox.Checked = Program.EnableProxyByDefault;
        preReleaseCheckBox.Checked = Program.CheckPreReleases;
        defaultAppStatusComboBox.SelectedIndex = (int)Program.DefaultAppStatus;
        gamesLayoutComboBox.SelectedIndex = (int)Program.GamesLayout;
        wasDarkModeEnabled = Program.DarkModeEnabled;
        wasSortByName = Program.SortByName;
        wasEnableProxyByDefault = Program.EnableProxyByDefault;
        wasGamesLayout = Program.GamesLayout;
        wasLanguage = Program.Language;
    }

    private void OnSaveClick(object sender, EventArgs e)
    {
        Program.DarkModeEnabled = darkModeCheckBox.Checked;
        Program.Language = languageComboBox.SelectedIndex is >= 0 and <= 2
            ? (AppLanguage)languageComboBox.SelectedIndex
            : AppLanguage.Auto;
        Program.BlockProtectedGames = blockedGamesCheckBox.Checked;
        Program.SortByName = sortByNameCheckBox.Checked;
        Program.EnableProxyByDefault = enableProxyByDefaultCheckBox.Checked;
        Program.CheckPreReleases = preReleaseCheckBox.Checked;
        Program.DefaultAppStatus = (DefaultAppStatus)defaultAppStatusComboBox.SelectedIndex;
        Program.GamesLayout = (GamesLayout)gamesLayoutComboBox.SelectedIndex;

        ProgramData.SaveSettings(Program.AppSettings);

        if (wasDarkModeEnabled != darkModeCheckBox.Checked)
        {
            ThemeManager.ApplyToAllOpenForms();
            if (DebugForm.IsOpen)
                ThemeManager.Apply(DebugForm.Current);
        }

        if (wasLanguage != Program.Language)
            MainForm.Current?.ApplyLocalization();

        if (wasSortByName != sortByNameCheckBox.Checked)
            MainForm.Current?.UpdateSortOrder(sortByNameCheckBox.Checked);

        if (wasEnableProxyByDefault != Program.EnableProxyByDefault)
            MainForm.Current?.ApplyProxyDefaults();

        if (wasGamesLayout != Program.GamesLayout)
            MainForm.Current?.ApplyGamesLayout(Program.GamesLayout);

        DialogResult = DialogResult.OK;
        Close();
    }

    private void OnCancelClick(object sender, EventArgs e)
    {
        DialogResult = DialogResult.Cancel;
        Close();
    }

    private void OnExportProfileClick(object sender, EventArgs e)
    {
        using SaveFileDialog saveDialog = new()
        {
            Title = L.Get("Export ElPrimoInstaller Profile", "Exportar perfil de ElPrimoInstaller"),
            Filter = "JSON Profile (*.json)|*.json",
            FileName = $"ElPrimoInstaller-profile-{DateTime.Now:yyyyMMdd}.json",
            OverwritePrompt = true
        };
        if (saveDialog.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            string json = ProgramData.ExportProfileJson();
            saveDialog.FileName.WriteFileAtomic(json, Encoding.UTF8);
            using DialogForm info = new(this);
            _ = info.Show(SystemIcons.Information,
                L.Get("Profile exported successfully to:\n", "Perfil exportado correctamente en:\n") + saveDialog.FileName,
                acceptButtonText: "OK",
                customFormText: L.Get("Export Profile", "Exportar perfil"));
        }
        catch (Exception ex)
        {
            using DialogForm err = new(this);
            _ = err.Show(SystemIcons.Error,
                L.Get("Failed to export profile:\n", "Error al exportar el perfil:\n") + ex.Message,
                acceptButtonText: "OK",
                customFormText: L.Get("Export Error", "Error al exportar"));
        }
    }

    private void OnImportProfileClick(object sender, EventArgs e)
    {
        using OpenFileDialog openDialog = new()
        {
            Title = L.Get("Import ElPrimoInstaller Profile", "Importar perfil de ElPrimoInstaller"),
            Filter = "JSON Profile (*.json)|*.json",
            CheckFileExists = true
        };
        if (openDialog.ShowDialog(this) != DialogResult.OK)
            return;

        try
        {
            string json = File.ReadAllText(openDialog.FileName, Encoding.UTF8);
            if (!ProgramData.TryImportProfileJson(json, out string error))
            {
                using DialogForm err = new(this);
                _ = err.Show(SystemIcons.Error,
                    L.Get("Could not import profile:\n", "No se pudo importar el perfil:\n") + error,
                    acceptButtonText: "OK",
                    customFormText: L.Get("Import Error", "Error al importar"));
                return;
            }

            LoadSettings();
            ThemeManager.ApplyToAllOpenForms();
            ProgramData.ProfileImported = true;

            using DialogForm ok = new(this);
            _ = ok.Show(SystemIcons.Information,
                L.Get("Profile imported successfully.", "Perfil importado correctamente."),
                acceptButtonText: "OK",
                customFormText: L.Get("Import Profile", "Importar perfil"));
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            using DialogForm err = new(this);
            _ = err.Show(SystemIcons.Error,
                L.Get("Failed to read profile file:\n", "Error al leer el archivo de perfil:\n") + ex.Message,
                acceptButtonText: "OK",
                customFormText: L.Get("Import Error", "Error al importar"));
        }
    }

    private void OnClearCacheClick(object sender, EventArgs e)
    {
        using DialogForm confirm = new(this);
        if (confirm.Show(SystemIcons.Warning,
                L.Get(
                    "This will delete all cached game data, installed game records, and proxy configurations.\n\nYour settings will be preserved. A fresh scan will be required on the next launch.",
                    "Esto eliminará los datos en caché, el registro de juegos instalados y las configuraciones de proxy.\n\nTus ajustes se conservarán. Se realizará un nuevo escaneo."),
                acceptButtonText: L.Get("Clear Cache", "Limpiar caché"),
                cancelButtonText: L.Get("Cancel", "Cancelar"),
                customFormText: L.Get("Clear Cached Data", "Limpiar datos en caché")) != DialogResult.OK)
            return;

        string cachePath = ProgramData.DirectoryPath + @"\Cache";
        if (Directory.Exists(cachePath))
        {
            foreach (string file in Directory.GetFiles(cachePath))
            {
                if (Path.GetFileName(file).Equals("settings.json", StringComparison.OrdinalIgnoreCase))
                    continue;
                try { File.Delete(file); } catch { /* skip locked files */ }
            }
            foreach (string dir in Directory.GetDirectories(cachePath))
            {
                try { Directory.Delete(dir, true); } catch { /* skip locked dirs */ }
            }
        }

        SteamPicsClient.ClearCache();
        ProgramData.ClearCooldownCache();
        HttpClientManager.ClearCache();
        ProgramData.CacheCleared = true;
        ProgramData.SaveSettings(Program.AppSettings);
        DialogResult = DialogResult.OK;
    }

    private async void OnReconfigureSteamCMDClick(object sender, EventArgs e)
    {
        using DialogForm confirm = new(this);
        if (confirm.Show(SystemIcons.Warning,
                L.Get(
                    "This will delete and re-download the SteamCMD installation.\n\nCached app data will be preserved.",
                    "Esto eliminará y volverá a descargar la instalación de SteamCMD.\n\nLos datos en caché de los juegos se conservarán."),
                acceptButtonText: L.Get("Reconfigure", "Reconfigurar"),
                cancelButtonText: L.Get("Cancel", "Cancelar"),
                customFormText: L.Get("Reconfigure SteamCMD", "Reconfigurar SteamCMD")) != DialogResult.OK)
            return;

        reconfigureSteamCMDButton.Enabled = false;
        reconfigureSteamCMDButton.Text = L.Get("Reconfiguring...", "Reconfigurando...");

        string steamCmdPath = ProgramData.DirectoryPath + @"\SteamCMD";
        await Task.Run(() =>
        {
            try { Directory.Delete(steamCmdPath, true); } catch { /* directory may not exist */ }
        });

        Progress<int> progress = new();
        _ = await SteamCMD.Setup(progress);

        Color originalColor = reconfigureSteamCMDButton.ForeColor;
        reconfigureSteamCMDButton.Text = L.Get("Complete", "Completado");
        reconfigureSteamCMDButton.ForeColor = Color.Green;
        await Task.Delay(2000);
        reconfigureSteamCMDButton.Text = L.Get("Reconfigure SteamCMD", "Reconfigurar SteamCMD");
        reconfigureSteamCMDButton.ForeColor = originalColor;
        reconfigureSteamCMDButton.Enabled = true;
    }

    private void OnOpenLogDirClick(object sender, EventArgs e) => Diagnostics.OpenDirectoryInFileExplorer(ProgramData.LogsPath);

    private void OnCheckForUpdatesClick(object sender, EventArgs e) => UpdateForm.ShowUpdateCheck(this);
}
