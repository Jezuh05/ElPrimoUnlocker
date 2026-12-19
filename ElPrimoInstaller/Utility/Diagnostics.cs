using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace ElPrimoInstaller.Utility;

internal static class Diagnostics
{
    private static string nppPath;

    private static string NppPath
    {
        get
        {
            nppPath ??= Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Notepad++", "", null) as string;
            nppPath ??= Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432NODE\Notepad++", "", null) as string;
            return nppPath;
        }
    }

    internal static string GetNotepadPath()
    {
        if (NppPath is not null)
        {
            string npp = Path.Combine(NppPath, "notepad++.exe");
            if (npp.FileExists())
                return npp;
        }

        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "notepad.exe");
    }

    internal static void OpenFileInNotepad(string path)
    {
        if (NppPath is not null)
        {
            string npp = Path.Combine(NppPath, "notepad++.exe");
            if (npp.FileExists())
            {
                OpenFileInNotepadPlusPlus(npp, path);
                return;
            }
        }

        OpenFileInWindowsNotepad(path);
    }

    private static void OpenFileInNotepadPlusPlus(string npp, string path)
    {
        ProcessStartInfo startInfo = new() { FileName = npp };
        startInfo.ArgumentList.Add(path);
        _ = Process.Start(startInfo);
    }

    private static void OpenFileInWindowsNotepad(string path)
    {
        ProcessStartInfo startInfo = new() { FileName = "notepad.exe" };
        startInfo.ArgumentList.Add(path);
        _ = Process.Start(startInfo);
    }

    internal static void OpenDirectoryInFileExplorer(string path)
    {
        ProcessStartInfo startInfo = new() { FileName = "explorer.exe" };
        startInfo.ArgumentList.Add(path);
        _ = Process.Start(startInfo);
    }

    internal static void OpenUrlInInternetBrowser(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri uri) ||
            uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            return;

        _ = Process.Start(new ProcessStartInfo { FileName = uri.AbsoluteUri, UseShellExecute = true });
    }

    internal static bool CanLaunchGame(Selection selection)
    {
        if (selection is null || selection.Id == "PL")
            return false;
        if (CanValidateSteamGame(selection))
            return true;
        string exe = selection.PrimaryExecutablePath;
        return !string.IsNullOrWhiteSpace(exe) && exe.FileExists();
    }

    internal static bool CanValidateSteamGame(Selection selection)
        => selection is { Platform: Platform.Steam } &&
           !ProgramData.IsCustomGame(selection.Platform, selection.Id) &&
           int.TryParse(selection.Id, out int appId) && appId > 0 &&
           Platforms.Steam.SteamLibrary.InstallPath.DirectoryExists();

    internal static void ValidateSteamGame(Selection selection)
    {
        if (!CanValidateSteamGame(selection))
            return;

        try
        {
            _ = Process.Start(new ProcessStartInfo
            {
                FileName = $"steam://validate/{selection.Id}",
                UseShellExecute = true
            });
        }
        catch (Exception e)
        {
            ProgramData.Log.Warn($"[Diagnostics] Failed to trigger Steam validation for '{selection.Name}': {e.Message}");
        }
    }

    internal static void LaunchGame(Selection selection)
    {
        if (selection is null)
            return;

        try
        {
            if (selection.Platform is Platform.Steam &&
                !ProgramData.IsCustomGame(selection.Platform, selection.Id) &&
                int.TryParse(selection.Id, out int appId) && appId > 0 &&
                Platforms.Steam.SteamLibrary.InstallPath.DirectoryExists())
            {
                _ = Process.Start(new ProcessStartInfo
                {
                    FileName = $"steam://rungameid/{appId}",
                    UseShellExecute = true
                });
                return;
            }

            string exe = selection.PrimaryExecutablePath;
            if (!string.IsNullOrWhiteSpace(exe) && exe.FileExists())
            {
                _ = Process.Start(new ProcessStartInfo
                {
                    FileName = exe,
                    WorkingDirectory = Path.GetDirectoryName(exe) ?? selection.RootDirectory,
                    UseShellExecute = true
                });
            }
        }
        catch (Exception e)
        {
            ProgramData.Log.Warn($"[Diagnostics] Failed to launch game '{selection.Name}': {e.Message}");
        }
    }

    internal static string ResolvePath(this string path)
    {
        if (path is null || !path.FileExists() && !path.DirectoryExists())
            return null;
        DirectoryInfo info = new(path);
        if (info.Parent is null)
            return info.Name.ToUpperInvariant();
        string parent = ResolvePath(info.Parent.FullName);
        try
        {
            FileSystemInfo[] infos = info.Parent.GetFileSystemInfos(info.Name);
            string name = infos.Length > 0 ? infos[0].Name : info.Name;
            return parent is null ? name : Path.Combine(parent, name);
        }
        catch
        {
            // Fall back to the raw name if the filesystem call fails (e.g. on a slow external drive)
            return parent is null ? info.Name : Path.Combine(parent, info.Name);
        }
    }
}