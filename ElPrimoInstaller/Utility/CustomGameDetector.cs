using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using ElPrimoInstaller.Resources;
using static ElPrimoInstaller.Resources.Resources;

namespace ElPrimoInstaller.Utility;

internal sealed record DetectedCustomGame(
    Platform Platform,
    string Id,
    string Name,
    string RootDirectory,
    HashSet<string> DllDirectories,
    List<(string directory, BinaryType binaryType)> ExecutableDirectories);

internal static class CustomGameDetector
{
    internal static string ComputeFolderId(string directory)
    {
        string normalized = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .ToUpperInvariant();
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
        return Convert.ToHexString(hash)[..10];
    }

    internal static string TryReadSteamAppId(string rootDirectory, IEnumerable<string> dllDirectories = null)
    {
        List<string> candidateDirs = [rootDirectory];
        if (dllDirectories is not null)
            foreach (string dir in dllDirectories)
                if (!string.IsNullOrWhiteSpace(dir) &&
                    !candidateDirs.Contains(dir, StringComparer.OrdinalIgnoreCase))
                    candidateDirs.Add(dir);

        foreach (string dir in candidateDirs)
        {
            string appIdTxt = Path.Combine(dir, "steam_appid.txt");
            if (File.Exists(appIdTxt))
            {
                try
                {
                    string raw = File.ReadAllText(appIdTxt, Encoding.UTF8).Trim();
                    if (int.TryParse(raw, out int parsed) && parsed > 0)
                        return parsed.ToString(System.Globalization.CultureInfo.InvariantCulture);
                }
                catch
                {
                    // ignored
                }
            }

            string creamIni = Path.Combine(dir, "cream_api.ini");
            if (File.Exists(creamIni))
            {
                try
                {
                    foreach (string line in File.ReadLines(creamIni))
                    {
                        string trimmed = line.Trim();
                        if (!trimmed.StartsWith("appid", StringComparison.OrdinalIgnoreCase) || !trimmed.Contains('='))
                            continue;
                        string rhs = trimmed.Split('=', 2)[1].Trim();
                        if (int.TryParse(rhs, out int parsed) && parsed > 0)
                            return parsed.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    }
                }
                catch
                {
                    // ignored
                }
            }
        }

        return null;
    }

    internal static async Task<DetectedCustomGame> DetectAsync(string rawDirectory)
    {
        if (string.IsNullOrWhiteSpace(rawDirectory))
            return null;

        string directory = rawDirectory.ResolvePath();
        if (string.IsNullOrWhiteSpace(directory) || !directory.DirectoryExists())
            return null;

        string folderName = new DirectoryInfo(directory).Name;
        List<(string directory, BinaryType binaryType)> executableDirectories =
            await directory.GetExecutableDirectories(true) ?? [];

        HashSet<string> steamDirs = await directory.GetDllDirectoriesFromGameDirectory(Platform.Steam);
        if (steamDirs is { Count: > 0 })
        {
            string appId = TryReadSteamAppId(directory, steamDirs) ?? $"custom_steam_{ComputeFolderId(directory)}";
            return new DetectedCustomGame(Platform.Steam, appId, folderName, directory, steamDirs, executableDirectories);
        }

        HashSet<string> epicDirs = await directory.GetDllDirectoriesFromGameDirectory(Platform.Epic);
        if (epicDirs is { Count: > 0 })
        {
            string id = $"custom_epic_{ComputeFolderId(directory)}";
            return new DetectedCustomGame(Platform.Epic, id, folderName, directory, epicDirs, executableDirectories);
        }

        HashSet<string> ubiDirs = await directory.GetDllDirectoriesFromGameDirectory(Platform.Ubisoft);
        if (ubiDirs is { Count: > 0 })
        {
            string id = $"custom_ubi_{ComputeFolderId(directory)}";
            return new DetectedCustomGame(Platform.Ubisoft, id, folderName, directory, ubiDirs, executableDirectories);
        }

        // Steam proxy-only game folder with steam_appid.txt and valid game executable(s)
        string fallbackSteamAppId = TryReadSteamAppId(directory);
        if (fallbackSteamAppId is not null && executableDirectories.Count > 0)
            return new DetectedCustomGame(Platform.Steam, fallbackSteamAppId, folderName, directory, [], executableDirectories);

        return null;
    }
}
