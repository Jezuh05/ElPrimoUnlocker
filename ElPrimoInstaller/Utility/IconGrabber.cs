using System;
using System.Drawing;

namespace ElPrimoInstaller.Utility;

internal static class IconGrabber
{
    internal const string SteamAppImagesPath =
        "https://cdn.cloudflare.steamstatic.com/steamcommunity/public/images/apps/";

    private const string GoogleFaviconsApiUrl = "https://www.google.com/s2/favicons";

    internal static Icon ToIcon(this Image image)
    {
        using Bitmap dialogIconBitmap = new(image, new(image.Width, image.Height));
        IntPtr hIcon = dialogIconBitmap.GetHicon();
        try
        {
            using Icon tempIcon = Icon.FromHandle(hIcon);
            return (Icon)tempIcon.Clone();
        }
        finally
        {
            _ = NativeImports.DestroyIcon(hIcon);
        }
    }

    internal static string GetDomainFaviconUrl(string domain, int size = 16) =>
        GoogleFaviconsApiUrl + $"?domain={domain}&sz={size}";

    internal static Image GetFileIconImage(this string path)
    {
        if (!path.FileExists())
            return null;
        using Icon icon = Icon.ExtractAssociatedIcon(path);
        return icon?.ToBitmap();
    }

    internal static Image GetNotepadImage() => GetFileIconImage(Diagnostics.GetNotepadPath());

    internal static Image GetCommandPromptImage() => GetFileIconImage(Environment.SystemDirectory + @"\cmd.exe");

    internal static Image GetFileExplorerImage() =>
        GetFileIconImage(Environment.GetFolderPath(Environment.SpecialFolder.Windows) + @"\explorer.exe");
}