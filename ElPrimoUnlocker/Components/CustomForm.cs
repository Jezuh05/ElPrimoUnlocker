using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;
using ElPrimoUnlocker.Forms;
using ElPrimoUnlocker.Utility;

namespace ElPrimoUnlocker.Components;

internal class CustomForm : Form
{
    internal CustomForm()
    {
        Icon = Properties.Resources.Icon;
        KeyPreview = true;
        KeyPress += OnKeyPress;
        ResizeRedraw = true;
        HelpButton = true;
        HelpButtonClicked += OnHelpButtonClicked;
    }

    internal CustomForm(IWin32Window owner) : this()
    {
        if (owner is not Form form)
            return;
        Owner = form;
        InheritLocation(form);
        SizeChanged += (_, _) => InheritLocation(form);
        form.Activated += OnActivation;
        FormClosing += (_, _) => form.Activated -= OnActivation;
        TopLevel = true;
    }

    protected override CreateParams CreateParams // Double buffering for all controls
    {
        get
        {
            CreateParams handleParam = base.CreateParams;
            handleParam.ExStyle |= 0x02; // WS_EX_COMPOSITED       
            return handleParam;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ThemeManager.Apply(this); // apply current theme (initial or toggled)
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        ThemeManager.Apply(this); // ensure late-added controls also themed
    }

    private void OnHelpButtonClicked(object sender, EventArgs args)
    {
        using DialogForm helpDialog = new(this);
        helpDialog.HelpButton = false;
        const string acidicoala = "https://github.com/acidicoala";
        string repository = $"https://github.com/{Program.RepositoryOwner}/{Program.RepositoryName}";
        string helpText = L.IsSpanish
            ? $"ElPrimoUnlocker v{Program.Version} — Hecho by {Program.Author}\n\n"
              + "Detecta automáticamente los juegos instalados de Steam, Epic, Heroic y Ubisoft (además de carpetas añadidas manualmente), "
              + "obtiene su lista de DLCs y permite desbloquear, configurar o revertir los unlockers con un clic.\n\n"
              + $"Incluye integrados [SmokeAPI v4.1.3]({acidicoala}/SmokeAPI), [CreamAPI v5.3.0.0](https://cs.rin.ru/forum/viewtopic.php?f=29&t=70576), "
              + $"[Koaloader v3.0.4]({acidicoala}/Koaloader), [ScreamAPI v4.0.0]({acidicoala}/ScreamAPI), [Uplay R1 Unlocker v2.0.0]({acidicoala}/UplayR1Unlocker) "
              + $"y [Uplay R2 Unlocker v3.0.1]({acidicoala}/UplayR2Unlocker). No necesitas descargar nada aparte.\n\n"
              + "MODO DE USO:\n"
              + "    1. Elige qué juegos quieres escanear (o arrastra la carpeta de un juego directamente a la ventana).\n"
              + "    2. Marca o desmarca los juegos y DLCs que quieras activar (puedes filtrar con la barra de búsqueda superior).\n"
              + "    3. Si un juego no carga los DLCs en modo directo o no trae steam_api.dll, activa la casilla \"Proxy\" en su fila.\n"
              + "    4. Pulsa \"Generar e Instalar\" y espera a que termine.\n"
              + "    5. Para dejar un juego de fábrica, márcalo y pulsa \"Desinstalar seleccionados\" (o clic derecho -> \"Verificar archivos en Steam\").\n\n"
              + "NOTA SOBRE [Sin archivos del DLC - Instalar manualmente]:\n"
              + "ElPrimoUnlocker es un desbloqueador de licencias, NO descarga archivos de DLC. Si un DLC ya viene dentro del juego base, "
              + "funcionará al instante; si aparece este aviso, significa que ese DLC tiene archivos propios que no están en tu disco y tendrás que copiarlos manualmente en la carpeta del juego.\n\n"
              + $"Datos y caché local: [{ProgramData.DirectoryPath}]()\n"
              + $"DLLs personalizadas (Overrides): [{ProgramData.OverridesPath}]()\n"
              + "Proyecto base original: [FroggMaster/CreamInstaller](https://github.com/FroggMaster/CreamInstaller)\n"
              + $"Repositorio: [GitHub]({repository})"
            : $"ElPrimoUnlocker v{Program.Version} — Made by {Program.Author}\n\n"
              + "Automatically finds all installed Steam, Epic, Heroic and Ubisoft games (plus manually added folders), "
              + "gathers their DLCs, and provides a clean graphical interface to unlock, configure, or revert DLC unlockers.\n\n"
              + $"Bundles [SmokeAPI v4.1.3]({acidicoala}/SmokeAPI), [CreamAPI v5.3.0.0](https://cs.rin.ru/forum/viewtopic.php?f=29&t=70576), "
              + $"[Koaloader v3.0.4]({acidicoala}/Koaloader), [ScreamAPI v4.0.0]({acidicoala}/ScreamAPI), [Uplay R1 Unlocker v2.0.0]({acidicoala}/UplayR1Unlocker) "
              + $"and [Uplay R2 Unlocker v3.0.1]({acidicoala}/UplayR2Unlocker).\n\n"
              + "USAGE:\n"
              + "    1. Choose which games to scan (or drag & drop a game folder directly onto the window).\n"
              + "    2. Select the games and DLCs you want to unlock (use the top search bar to filter).\n"
              + "    3. Enable \"Proxy\" on a game row if direct replacement is blocked or steam_api.dll is absent.\n"
              + "    4. Click \"Generate and Install\".\n"
              + "    5. To revert a game, select it and click \"Uninstall Selected\" (or right-click -> \"Verify Files in Steam\").\n\n"
              + "ABOUT [Missing DLC files - Install manually]:\n"
              + "ElPrimoUnlocker unlocks licenses; it does not download separate DLC files. When this tag appears, the DLC requires separate files that are not installed on disk and must be installed manually.\n\n"
              + $"Local cache & logs: [{ProgramData.DirectoryPath}]()\n"
              + $"Optional DLL overrides: [{ProgramData.OverridesPath}]()\n"
              + "Based on upstream project: [FroggMaster/CreamInstaller](https://github.com/FroggMaster/CreamInstaller)\n"
              + $"Repository: [GitHub]({repository})";

        _ = helpDialog.Show(SystemIcons.Information, helpText, customFormText: L.Get("Help", "Ayuda"));
    }

    private void OnActivation(object sender, EventArgs args) => Activate();

    internal void BringToFrontWithoutActivation()
    {
        bool topMost = TopMost;
        NativeImports.SetWindowPos(Handle, NativeImports.HWND_TOPMOST, 0, 0, 0, 0,
            NativeImports.SWP_NOACTIVATE | NativeImports.SWP_SHOWWINDOW | NativeImports.SWP_NOMOVE |
            NativeImports.SWP_NOSIZE);
        if (!topMost)
            NativeImports.SetWindowPos(Handle, NativeImports.HWND_NOTOPMOST, 0, 0, 0, 0,
                NativeImports.SWP_NOACTIVATE | NativeImports.SWP_SHOWWINDOW | NativeImports.SWP_NOMOVE |
                NativeImports.SWP_NOSIZE);
    }

    internal void InheritLocation(Form fromForm)
    {
        if (fromForm is null)
            return;
        int X = fromForm.Location.X + fromForm.Size.Width / 2 - Size.Width / 2;
        int Y = fromForm.Location.Y + fromForm.Size.Height / 2 - Size.Height / 2;
        Location = new(X, Y);
    }

    private void OnKeyPress(object s, KeyPressEventArgs e)
    {
        if (e.KeyChar != 'S')
            return; // Shift + S
        UpdateBounds();
        Rectangle bounds = Bounds;
        using Bitmap bitmap = new(Size.Width - 14, Size.Height - 7);
        using Graphics graphics = Graphics.FromImage(bitmap);
        graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
        using EncoderParameters encoding = new(1);
        using EncoderParameter encoderParam = new(Encoder.Quality, 100L);
        encoding.Param[0] = encoderParam;
        graphics.CopyFromScreen(new(bounds.Left + 7, bounds.Top), Point.Empty, new(Size.Width - 14, Size.Height - 7));
        Clipboard.SetImage(bitmap);
        e.Handled = true;
    }
}