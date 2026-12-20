using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows.Forms;
using ElPrimoUnlocker.Utility;

namespace ElPrimoUnlocker.Resources;

internal static class Resources
{
    private const string ResourcePrefix = "ElPrimoUnlocker.Resources.";
    private static HashSet<string> embeddedResources;

    internal static IReadOnlyList<string> OverrideSearchRoots { get; set; } =
    [
        ProgramData.LocalOverridesPath,
        ProgramData.OverridesPath
    ];

    internal static IEnumerable<string> GetOverrideRelativeCandidates(string resourceIdentifier)
    {
        if (string.IsNullOrWhiteSpace(resourceIdentifier))
            yield break;

        int firstDot = resourceIdentifier.IndexOf('.');
        if (firstDot <= 0 || firstDot >= resourceIdentifier.Length - 1)
            yield break;

        string category = resourceIdentifier[..firstDot];
        string rest = resourceIdentifier[(firstDot + 1)..];

        if (category.Equals("Koaloader", StringComparison.OrdinalIgnoreCase))
        {
            int secondDot = rest.IndexOf('.');
            if (secondDot > 0 && secondDot < rest.Length - 1)
            {
                string folder = rest[..secondDot];
                string fileName = rest[(secondDot + 1)..];
                int lastUnderscore = folder.LastIndexOf('_');
                if (lastUnderscore > 0)
                {
                    string dashedFolder = folder[..lastUnderscore] + "-" + folder[(lastUnderscore + 1)..];
                    yield return Path.Combine(category, dashedFolder, fileName);
                }

                yield return Path.Combine(category, folder, fileName);
                yield break;
            }
        }

        yield return Path.Combine(category, rest);
    }

    internal static bool IsValidPeOverrideFile(string filePath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                return false;
            FileInfo info = new(filePath);
            if (info.Length < 64)
                return false;
            using FileStream fs = new(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            Span<byte> header = stackalloc byte[2];
            return fs.Read(header) == 2 && header[0] == (byte)'M' && header[1] == (byte)'Z';
        }
        catch
        {
            return false;
        }
    }

    internal static string ResolveOverrideFile(string resourceIdentifier, IEnumerable<string> searchRoots = null)
    {
        IEnumerable<string> roots = searchRoots ?? OverrideSearchRoots;
        if (roots is null)
            return null;

        foreach (string root in roots)
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
                continue;

            foreach (string relative in GetOverrideRelativeCandidates(resourceIdentifier))
            {
                string candidate = Path.Combine(root, relative);
                if (!File.Exists(candidate))
                    continue;
                if (IsValidPeOverrideFile(candidate))
                    return candidate;
                ProgramData.Log.Warn($"[Resources] Ignoring invalid/corrupt override DLL (missing PE header): {candidate}");
            }
        }

        return null;
    }

    private static IEnumerable<string> GetResourceIdentifiersFor(ResourceIdentifier identifier) => identifier switch
    {
        ResourceIdentifier.Steamworks32 => ["SmokeAPI.steam_api.dll", "CreamAPI.steam_api.dll"],
        ResourceIdentifier.Steamworks64 => ["SmokeAPI.steam_api64.dll", "CreamAPI.steam_api64.dll"],
        ResourceIdentifier.EpicOnlineServices32 => ["ScreamAPI.EOSSDK-Win32-Shipping.dll"],
        ResourceIdentifier.EpicOnlineServices64 => ["ScreamAPI.EOSSDK-Win64-Shipping.dll"],
        ResourceIdentifier.Uplay32 => ["UplayR1.uplay_r1_loader.dll"],
        ResourceIdentifier.Uplay64 => ["UplayR1.uplay_r1_loader64.dll"],
        ResourceIdentifier.Upc32 => ["UplayR2.upc_r2_loader.dll"],
        ResourceIdentifier.Upc64 => ["UplayR2.upc_r2_loader64.dll"],
        ResourceIdentifier.Koaloader => EmbeddedResources.Where(r => r.StartsWith("Koaloader.", StringComparison.Ordinal)),
        _ => []
    };

    private static bool MatchesActiveOverrideMd5(string hash, ResourceIdentifier identifier)
    {
        if (string.IsNullOrEmpty(hash))
            return false;

        foreach (string resId in GetResourceIdentifiersFor(identifier))
        {
            string overrideFile = ResolveOverrideFile(resId);
            if (overrideFile is not null && string.Equals(overrideFile.ComputeMD5(), hash, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static readonly Dictionary<ResourceIdentifier, HashSet<string>> ResourceMD5s = new()
    {
        [ResourceIdentifier.Koaloader] = Koaloader.ResourceMD5s[ResourceIdentifier.Koaloader],
        [ResourceIdentifier.EpicOnlineServices32] = ScreamAPI.ResourceMD5s[ResourceIdentifier.EpicOnlineServices32],
        [ResourceIdentifier.EpicOnlineServices64] = ScreamAPI.ResourceMD5s[ResourceIdentifier.EpicOnlineServices64],
        [ResourceIdentifier.Steamworks32] = CreamAPI.ResourceMD5s[ResourceIdentifier.Steamworks32]
            .Union(SmokeAPI.ResourceMD5s[ResourceIdentifier.Steamworks32]).ToHashSet(),
        [ResourceIdentifier.Steamworks64] = CreamAPI.ResourceMD5s[ResourceIdentifier.Steamworks64]
            .Union(SmokeAPI.ResourceMD5s[ResourceIdentifier.Steamworks64]).ToHashSet(),
        [ResourceIdentifier.Uplay32] = UplayR1.ResourceMD5s[ResourceIdentifier.Uplay32],
        [ResourceIdentifier.Uplay64] = UplayR1.ResourceMD5s[ResourceIdentifier.Uplay64],
        [ResourceIdentifier.Upc32] = UplayR2.ResourceMD5s[ResourceIdentifier.Upc32],
        [ResourceIdentifier.Upc64] = UplayR2.ResourceMD5s[ResourceIdentifier.Upc64]
    };

    internal static HashSet<string> EmbeddedResources
    {
        get
        {
            if (embeddedResources is not null)
                return embeddedResources;
            string[] names = Assembly.GetExecutingAssembly().GetManifestResourceNames();
            embeddedResources = [];
            foreach (string resourceName in names.Where(n =>
                         n.StartsWith(ResourcePrefix, StringComparison.Ordinal)))
                _ = embeddedResources.Add(resourceName[ResourcePrefix.Length..]);
            return embeddedResources;
        }
    }

    internal static void WriteManifestResource(this string resourceIdentifier, string filePath)
    {
        string overrideFile = ResolveOverrideFile(resourceIdentifier);
        if (overrideFile is not null)
        {
            ProgramData.Log.Info($"[Resources] Using local override DLL: {overrideFile} -> {filePath}", LogDestination.Unlocker);
            while (!Program.Canceled)
                try
                {
                    Path.GetDirectoryName(filePath)?.CreateDirectory();
                    File.Copy(overrideFile, filePath, true);
                    filePath.InvalidateMd5Cache();
                    return;
                }
                catch (Exception e)
                {
                    ProgramData.Log.Error($"[Resources] Failed to copy override DLL: {overrideFile} -> {filePath}", e);
                    if (filePath.IOWarn("Failed to copy local override DLL (" + resourceIdentifier + ")", e) is
                        not DialogResult.OK)
                        return;
                }
            return;
        }

        ProgramData.Log.Info($"[Resources] Writing manifest resource: {resourceIdentifier} -> {filePath}", LogDestination.Scan);
        while (!Program.Canceled)
            try
            {
                using Stream resource = Assembly.GetExecutingAssembly()
                    .GetManifestResourceStream(ResourcePrefix + resourceIdentifier);
                Path.GetDirectoryName(filePath)?.CreateDirectory();
                using FileStream file = new(filePath, FileMode.Create, FileAccess.Write);
                resource?.CopyTo(file);
                filePath.InvalidateMd5Cache();
                break;
            }
            catch (Exception e)
            {
                ProgramData.Log.Error($"[Resources] Failed to write manifest resource: {resourceIdentifier} -> {filePath}", e);
                if (filePath.IOWarn("Failed to write a crucial manifest resource (" + resourceIdentifier + ")", e) is
                    not DialogResult.OK)
                    break;
            }
    }

    internal static bool WriteResource(this byte[] resource, string filePath)
    {
        ProgramData.Log.Info($"[Resources] Writing resource ({resource.Length} bytes) -> {filePath}", LogDestination.Scan);
        while (!Program.Canceled)
            try
            {
                Path.GetDirectoryName(filePath)?.CreateDirectory();
                using FileStream fileStream = new(filePath, FileMode.Create, FileAccess.Write);
                fileStream.Write(resource);
                filePath.InvalidateMd5Cache();
                return true;
            }
            catch (Exception e)
            {
                ProgramData.Log.Error($"[Resources] Failed to write resource -> {filePath}", e);
                if (filePath.IOWarn("Failed to write a crucial resource", e) is not DialogResult.OK)
                    break;
            }

        return false;
    }

    internal static bool TryGetFileBinaryType(this string path, out BinaryType binaryType) =>
        NativeImports.GetBinaryType(path, out binaryType);

    internal static async Task<List<(string directory, BinaryType binaryType)>> GetExecutableDirectories(
        this string rootDirectory, bool filterCommon = false,
        Func<string, bool> validFunc = null)
        => await Task.Run(async ()
            => (await rootDirectory.GetExecutables(filterCommon, validFunc)
                ?? (filterCommon || validFunc is not null ? await rootDirectory.GetExecutables() : null))?.Select(e =>
            {
                e.path = Path.GetDirectoryName(e.path);
                return e;
            }).DistinctBy(e => e.path).ToList() ?? []);

    internal static async Task<List<(string path, BinaryType binaryType)>> GetExecutables(this string rootDirectory,
        bool filterCommon = false,
        Func<string, bool> validFunc = null)
        => await Task.Run(() =>
        {
            List<(string path, BinaryType binaryType)> executables = [];
            if (Program.Canceled || !rootDirectory.DirectoryExists())
                return null;
            foreach (string path in rootDirectory.EnumerateDirectory("*.exe", true))
            {
                if (Program.Canceled)
                    return null;
                if (executables.All(e => e.path != path) && (!filterCommon ||
                                                             !rootDirectory.IsCommonIncorrectExecutable(path))
                                                         && (validFunc is null || validFunc(path)) &&
                                                         path.TryGetFileBinaryType(out BinaryType binaryType) &&
                                                         binaryType is BinaryType.BIT64 or BinaryType.BIT32)
                    executables.Add((path, binaryType));
            }

            return executables.Count > 0 ? executables : null;
        });

    internal static bool IsCommonIncorrectExecutable(this string rootDirectory, string path)
    {
        string subPath = path[rootDirectory.Length..].ToUpperInvariant();
        return subPath.Contains("SETUP") || subPath.Contains("REDIST") || subPath.Contains("SUPPORT")
               || subPath.Contains("CRASH") && (subPath.Contains("PAD") || subPath.Contains("REPORT")) ||
               subPath.Contains("HELPER") || subPath.Contains("CEFPROCESS")
               || subPath.Contains("ZFGAMEBROWSER") || subPath.Contains("MONO") || subPath.Contains("PLUGINS") ||
               subPath.Contains("MODDING")
               || subPath.Contains("MOD") && subPath.Contains("MANAGER") || subPath.Contains("BATTLEYE") ||
               subPath.Contains("ANTICHEAT");
    }

    internal static async Task<HashSet<string>> GetDllDirectoriesFromGameDirectory(this string gameDirectory,
        Platform platform)
        => await Task.Run(() =>
        {
            HashSet<string> dllDirectories = [];
            if (Program.Canceled || !gameDirectory.DirectoryExists())
                return null;
            foreach (string directory in gameDirectory.EnumerateSubdirectories("*", true).Append(gameDirectory))
            {
                if (Program.Canceled)
                    return null;
                string subDirectory = directory.ResolvePath();
                if (subDirectory is null || dllDirectories.Contains(subDirectory))
                    continue;
                bool koaloaderInstalled = Koaloader.AutoLoadDLLs
                    .Select(pair => directory + @"\" + pair.dll)
                    .Concat(Koaloader.PayloadDLLs.Select(dll => directory + @"\" + dll))
                    .Any(path => path.FileExists() && path.IsResourceFile());
                if (platform is Platform.Steam or Platform.Paradox)
                {
                    subDirectory.GetSmokeApiComponents(out string api, out string api_o, out string api64,
                        out string api64_o, out string old_config,
                        out string config, out string old_log, out string log, out string cache);
                    if (api.FileExists() || api_o.FileExists() || api64.FileExists() || api64_o.FileExists()
                        || (old_config.FileExists() || config.FileExists() || old_log.FileExists() ||
                            log.FileExists() || cache.FileExists())
                        && !koaloaderInstalled)
                        _ = dllDirectories.Add(subDirectory);
                }

                if (platform is Platform.Epic or Platform.Paradox)
                {
                    subDirectory.GetScreamApiComponents(out string api32, out string api32_o, out string api64,
                        out string api64_o, out string old_config, out string config,
                        out string old_log, out string log);
                    if (api32.FileExists() || api32_o.FileExists() || api64.FileExists() || api64_o.FileExists()
                        || (config.FileExists() || log.FileExists()) && !koaloaderInstalled)
                        _ = dllDirectories.Add(subDirectory);
                }

                if (platform is Platform.Ubisoft)
                {
                    subDirectory.GetUplayR1Components(out string api32, out string api32_o, out string api64,
                        out string api64_o, out string config,
                        out string log);
                    if (api32.FileExists() || api32_o.FileExists() || api64.FileExists() || api64_o.FileExists()
                        || (config.FileExists() || log.FileExists()) && !koaloaderInstalled)
                        _ = dllDirectories.Add(subDirectory);
                    subDirectory.GetUplayR2Components(out string old_api32, out string old_api64, out api32,
                        out api32_o, out api64, out api64_o, out config,
                        out log);
                    if (old_api32.FileExists() || old_api64.FileExists() || api32.FileExists() ||
                        api32_o.FileExists() || api64.FileExists()
                        || api64_o.FileExists() || (config.FileExists() || log.FileExists()) && !koaloaderInstalled)
                        _ = dllDirectories.Add(subDirectory);
                }
            }

            return dllDirectories.Count > 0 ? dllDirectories : null;
        });

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> Md5HashCache = new();
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> Sha256HashCache = new();
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> ManifestMd5Cache = new();
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> ManifestSha256Cache = new();

    /// <summary>Drops the cached hash of a file, so a replaced or deleted file is hashed again.</summary>
    internal static void InvalidateMd5Cache(this string filePath)
    {
        _ = Md5HashCache.TryRemove(filePath, out _);
        _ = Sha256HashCache.TryRemove(filePath, out _);
    }

    internal static string ComputeSHA256(this string filePath)
    {
        if (Sha256HashCache.TryGetValue(filePath, out string cached))
            return cached;
        string hash = filePath.FileExists() && filePath.ReadFileBytes(true) is { } bytes
            ? Convert.ToHexString(SHA256.HashData(bytes))
            : null;
        if (Sha256HashCache.Count >= 1024)
            Sha256HashCache.Clear();
        Sha256HashCache[filePath] = hash;
        return hash;
    }

    internal static string GetManifestResourceSHA256(this string resourceIdentifier)
    {
        string overrideFile = ResolveOverrideFile(resourceIdentifier);
        if (overrideFile is not null)
        {
            overrideFile.InvalidateMd5Cache();
            return overrideFile.ComputeSHA256();
        }

        if (ManifestSha256Cache.TryGetValue(resourceIdentifier, out string cached))
            return cached;

        using Stream resource = Assembly.GetExecutingAssembly()
            .GetManifestResourceStream(ResourcePrefix + resourceIdentifier);
        if (resource is null)
            return null;
        using MemoryStream buffer = new();
        resource.CopyTo(buffer);
        string hash = Convert.ToHexString(SHA256.HashData(buffer.GetBuffer().AsSpan(0, (int)buffer.Length)));
        ManifestSha256Cache[resourceIdentifier] = hash;
        return hash;
    }

#pragma warning disable CA5351
    internal static string ComputeMD5(this string filePath)
    {
        if (Md5HashCache.TryGetValue(filePath, out string cached))
            return cached;
        string hash = filePath.FileExists() && filePath.ReadFileBytes(true) is { } bytes
            ? Convert.ToHexString(MD5.HashData(bytes))
            : null;
        if (Md5HashCache.Count >= 1024)
            Md5HashCache.Clear();
        Md5HashCache[filePath] = hash;
        return hash;
    }
#pragma warning restore CA5351

    /// <summary>The hash of an embedded resource (or active local override DLL), used to keep a file that already matches it.</summary>
    internal static string GetManifestResourceMD5(this string resourceIdentifier)
    {
        string overrideFile = ResolveOverrideFile(resourceIdentifier);
        if (overrideFile is not null)
        {
            overrideFile.InvalidateMd5Cache();
            return overrideFile.ComputeMD5();
        }

        if (ManifestMd5Cache.TryGetValue(resourceIdentifier, out string cached))
            return cached;

        using Stream resource = Assembly.GetExecutingAssembly()
            .GetManifestResourceStream(ResourcePrefix + resourceIdentifier);
        if (resource is null)
            return null;
        using MemoryStream buffer = new();
        resource.CopyTo(buffer);
#pragma warning disable CA5351
        string hash = Convert.ToHexString(MD5.HashData(buffer.GetBuffer().AsSpan(0, (int)buffer.Length)));
#pragma warning restore CA5351
        ManifestMd5Cache[resourceIdentifier] = hash;
        return hash;
    }

    /// <summary>Whether the file already is the given embedded resource, so it does not have to be written.</summary>
    internal static bool MatchesManifestResource(this string filePath, string resourceIdentifier)
        => !string.IsNullOrWhiteSpace(resourceIdentifier) && filePath.FileExists() &&
           filePath.ComputeMD5() == resourceIdentifier.GetManifestResourceMD5();

    internal static bool IsResourceFile(this string filePath, ResourceIdentifier identifier)
        => filePath.ComputeMD5() is { } hash &&
           (ResourceMD5s[identifier].Contains(hash) || MatchesActiveOverrideMd5(hash, identifier));

    internal static bool IsResourceFile(this string filePath) => filePath.ComputeMD5() is { } hash &&
                                                                 (ResourceMD5s.Values.Any(hashes => hashes.Contains(hash)) ||
                                                                  ResourceMD5s.Keys.Any(id => MatchesActiveOverrideMd5(hash, id)));

    internal enum BinaryType
    {
        Unknown = -1,
        BIT32 = 0,
        BIT64 = 6
    }

    internal enum ResourceIdentifier
    {
        Koaloader,
        Steamworks32,
        Steamworks64,
        EpicOnlineServices32,
        EpicOnlineServices64,
        Uplay32,
        Uplay64,
        Upc32,
        Upc64
    }
}