using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using ElPrimoInstaller.Utility;
using Newtonsoft.Json.Linq;

namespace ElPrimoInstaller.Platforms.Epic.Heroic;

internal static class HeroicLibrary
{
    internal static readonly string HeroicLibraryPath
        = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) +
          @"\heroic\store_cache\legendary_library.json";

    private static readonly string HeroicInstalledPath
        = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) +
          @"\heroic\legendaryConfig\legendary\installed.json";

    private static Dictionary<string, string> ReadLegendaryInstalledPaths()
    {
        Dictionary<string, string> paths = new(StringComparer.OrdinalIgnoreCase);
        if (!HeroicInstalledPath.FileExists())
            return paths;

        try
        {
            string installedJson = HeroicInstalledPath.ReadFile();
            if (string.IsNullOrWhiteSpace(installedJson))
                return paths;

            JObject root = JObject.Parse(installedJson);
            foreach (JProperty prop in root.Properties())
            {
                string installPath = prop.Value?["install_path"]?.ToString();
                if (!string.IsNullOrWhiteSpace(installPath))
                    paths[prop.Name] = installPath;
            }
        }
        catch
        {
            // ignored
        }

        return paths;
    }

    internal static async Task GetGames(List<Manifest> games)
        => await Task.Run(() =>
        {
            string libraryPath = HeroicLibraryPath;
            if (!libraryPath.FileExists())
                return;
            string libraryJson = libraryPath.ReadFile();
            if (string.IsNullOrWhiteSpace(libraryJson))
                return;

            Dictionary<string, string> installedByAppName = ReadLegendaryInstalledPaths();
            try
            {
                JObject library = JObject.Parse(libraryJson);
                if (!library.TryGetValue("library", out JToken libraryToken) || libraryToken is not JArray libraryArray)
                    return;
                foreach (JToken token in libraryArray)
                    try
                    {
                        HeroicAppData appData = token.ToObject<HeroicAppData>();
                        if (appData is null || string.IsNullOrWhiteSpace(appData.Namespace))
                            continue;

                        string rawInstallPath = appData.Install?.InstallPath;
                        if (string.IsNullOrWhiteSpace(rawInstallPath) &&
                            !string.IsNullOrWhiteSpace(appData.AppName))
                            _ = installedByAppName.TryGetValue(appData.AppName, out rawInstallPath);

                        if (string.IsNullOrWhiteSpace(rawInstallPath))
                            continue;

                        string resolvedPath = rawInstallPath.ResolvePath();
                        if (string.IsNullOrWhiteSpace(resolvedPath))
                            continue;

                        Manifest manifest = new()
                        {
                            DisplayName = appData.Title,
                            CatalogNamespace = appData.Namespace,
                            InstallLocation = resolvedPath
                        };
                        if (games.All(g => g.CatalogNamespace != manifest.CatalogNamespace))
                            games.Add(manifest);
                    }
                    catch
                    {
                        // ignored
                    }
            }
            catch
            {
                // ignored
            }
        });
}