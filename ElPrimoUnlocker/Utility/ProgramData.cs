using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Channels;
using System.Threading.Tasks;
using System.Windows.Forms;
using ElPrimoUnlocker;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;

namespace ElPrimoUnlocker.Utility;

internal enum LogDestination { App, Scan, Steam, Unlocker }

internal enum LogLevel { Info, Warning, Error }

internal enum InstalledUnlocker
{
    None = 0,
    CreamAPI,
    SmokeAPI,
    ScreamAPI,
    UplayR1,
    UplayR2,
    Koaloader
}

/// <summary>Describes how a system DLL proxy loads the DLC unlocker.</summary>
internal enum ProxyKind
{
    /// <summary>The unlocker ships its own forwarded exports for winmm/winhttp/version.</summary>
    Native = 0,

    /// <summary>A Koaloader proxy DLL (one of the 22 embedded proxies) loads the unlocker as a module.</summary>
    Koaloader = 1
}

internal sealed class InstalledDlcRecord
{
    public string DlcType { get; set; }
    public string Id { get; set; }
    public string Name { get; set; }
    public bool Enabled { get; set; }
}

internal sealed class InstalledGameRecord
{
    [JsonConverter(typeof(StringEnumConverter))]
    public Platform Platform { get; set; }
    public string Id { get; set; }
    public string Name { get; set; }
    public string RootDirectory { get; set; }
    [JsonConverter(typeof(StringEnumConverter))]
    public InstalledUnlocker Unlocker { get; set; }
    public bool UseProxy { get; set; }

    [JsonProperty("Proxy DLL Name")]
    public string ProxyDllName { get; set; }

    [JsonProperty("Proxy Kind")]
    [JsonConverter(typeof(StringEnumConverter))]
    public ProxyKind ProxyKind { get; set; }

    public bool UseExtraProtection { get; set; }
    public List<InstalledDlcRecord> Dlc { get; set; } = [];
}

internal sealed class CustomGameRecord
{
    [JsonConverter(typeof(StringEnumConverter))]
    public Platform Platform { get; set; }
    public string Id { get; set; }
    public string Name { get; set; }
    public string RootDirectory { get; set; }
}

internal sealed class ProxyChoiceDto
{
    [JsonConverter(typeof(StringEnumConverter))]
    public Platform Platform { get; set; }
    public string Id { get; set; }
    public string Proxy { get; set; }
    [JsonConverter(typeof(StringEnumConverter))]
    public ProxyKind Kind { get; set; }
    public bool Enabled { get; set; }
}

internal sealed class PlatformIdDto
{
    [JsonConverter(typeof(StringEnumConverter))]
    public Platform Platform { get; set; }
    public string Id { get; set; }
}

internal sealed class ProfilePackage
{
    public int SchemaVersion { get; set; } = 1;
    public string ExportedBy { get; set; }
    public DateTime ExportedAtUtc { get; set; }
    public SettingsModel Settings { get; set; }
    public List<InstalledGameRecord> InstalledGames { get; set; } = [];
    public List<PlatformIdDto> ProgramChoices { get; set; } = [];
    public List<ProxyChoiceDto> ProxyChoices { get; set; } = [];
    public List<PlatformIdDto> ExtraProtectionChoices { get; set; } = [];
    public List<CustomGameRecord> CustomGames { get; set; } = [];
}

internal static class ProgramData
{
    private const string LegacyBrandName = "Cream" + "Installer";
    private const string PreviousBrandName = "ElPrimo" + "Installer";

    private static readonly string DirectoryPathOld =
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) + @"\" + LegacyBrandName;

    private static readonly string DirectoryPathLegacyBrand =
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData) + @"\" + LegacyBrandName;

    private static readonly string DirectoryPathPreviousBrand =
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData) + @"\" + PreviousBrandName;

    internal static readonly string DirectoryPath =
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData) + @"\ElPrimoUnlocker";

    internal static readonly string OverridesPath = DirectoryPath + @"\Overrides";
    internal static readonly string LocalOverridesPath = Path.Combine(AppContext.BaseDirectory, "overrides");

    private static readonly string CachePath = DirectoryPath + @"\Cache";

    internal static readonly string AppInfoPath = CachePath + @"\appinfo";
    private static readonly string AppInfoVersionPath = AppInfoPath + @"\version.txt";

    private static readonly Version MinimumAppInfoVersion = Version.Parse("1.0.0");

    internal static readonly string CooldownPath = CachePath + @"\cooldown";

    private static readonly string OldProgramChoicesPath = DirectoryPath + @"\choices.txt";
    private static readonly string OldProgramChoicesJsonPath = DirectoryPath + @"\choices.json";
    private static readonly string OldKoaloaderProxyChoicesPath = DirectoryPath + @"\proxies.json";
    private static readonly string OldExtraProtectionChoicesPath = DirectoryPath + @"\extraprotection.json";
    private static readonly string ProgramChoicesPath = CachePath + @"\saved-game-choices.json";
    private static readonly string KoaloaderProxyChoicesPath = CachePath + @"\proxies.json";
    private static readonly string ExtraProtectionChoicesPath = CachePath + @"\extraprotection.json";
    private static readonly string InstalledGamesPath = CachePath + @"\installed.json";
    private static readonly string CustomGamesPath = CachePath + @"\custom-games.json";
    private static readonly string SettingsPath = CachePath + @"\settings.json";

    internal static bool CacheCleared { get; set; }
    internal static bool ProfileImported { get; set; }

    internal static readonly string LogsPath = DirectoryPath + @"\Logs";
    internal static readonly string ScanLogPath = LogsPath + @"\game-scan.log";
    internal static readonly string SteamLogPath = LogsPath + @"\cream-steam.log";
    internal static readonly string AppLogPath = LogsPath + @"\ElPrimoUnlocker.log";
    internal static readonly string UnlockerLogPath = LogsPath + @"\unlocker.log";

internal readonly record struct LogEventArgs(string Message, LogDestination Destination, LogLevel Level, Exception Exception = null);

internal static event Action<LogEventArgs> OnLog;

    private static string FormatLogEntry(string message)
    {
        string timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
        return $"[{timestamp}] {message}{Environment.NewLine}";
    }

    private static string FormatLogErrorEntry(string message, Exception ex)
    {
        string timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture);
        return $"[{timestamp}] [ERROR] {message}{Environment.NewLine}[{timestamp}] [ERROR]   Exception: {ex}{Environment.NewLine}";
    }

    private readonly record struct LogEntry(string Path, string Text);

    private static readonly Channel<LogEntry> LogChannel = Channel.CreateUnbounded<LogEntry>();
    private static readonly Task LogConsumer;

    static ProgramData()
    {
        LogConsumer = ConsumeLogAsync();
    }

    private static async Task ConsumeLogAsync()
    {
        ChannelReader<LogEntry> reader = LogChannel.Reader;
        List<LogEntry> batch = new(64);
        while (await reader.WaitToReadAsync())
        {
            batch.Clear();
            while (reader.TryRead(out LogEntry entry))
            {
                batch.Add(entry);
                if (batch.Count >= 64)
                    break;
            }
            if (batch.Count > 0)
                FlushLogBatch(batch);
        }
    }

    private static void FlushLogBatch(List<LogEntry> entries)
    {
        try
        {
            foreach (IGrouping<string, LogEntry> group in entries.GroupBy(e => e.Path))
            {
                StringBuilder combined = new(group.Sum(e => e.Text.Length));
                foreach (LogEntry entry in group)
                    _ = combined.Append(entry.Text);
                File.AppendAllText(group.Key, combined.ToString(), Encoding.UTF8);
            }
        }
        catch
        {
            // ignored; logging must never crash the application
        }
    }

    private static string GetLogPath(LogDestination destination) => destination switch
    {
        LogDestination.Scan => ScanLogPath,
        LogDestination.Steam => SteamLogPath,
        LogDestination.Unlocker => UnlockerLogPath,
        _ => AppLogPath
    };

    internal static class Log
    {
        public static void Info(string message, LogDestination destination = LogDestination.App)
        {
            try
            {
                LogChannel.Writer.TryWrite(new LogEntry(GetLogPath(destination), FormatLogEntry(message)));
            }
            catch
            {
                // ignored; logging must never crash the application
            }
            OnLog?.Invoke(new LogEventArgs(message, destination, LogLevel.Info));
        }

        public static void Warn(string message)
        {
            try
            {
                LogChannel.Writer.TryWrite(new LogEntry(AppLogPath, FormatLogEntry($"[WARN] {message}")));
            }
            catch
            {
                // ignored; logging must never crash the application
            }
            OnLog?.Invoke(new LogEventArgs(message, LogDestination.App, LogLevel.Warning));
        }

        public static void Error(string message, Exception ex = null)
        {
            try
            {
                string entry = ex is not null
                    ? FormatLogErrorEntry(message, ex)
                    : FormatLogEntry($"[ERROR] {message}");
                LogChannel.Writer.TryWrite(new LogEntry(AppLogPath, entry));
            }
            catch
            {
                // ignored; logging must never crash the application
            }
            OnLog?.Invoke(new LogEventArgs(message, LogDestination.App, LogLevel.Error, ex));
        }
    }

    internal static void FlushLogs()
    {
        try
        {
            _ = LogChannel.Writer.TryComplete();
            _ = LogConsumer.Wait(TimeSpan.FromSeconds(2));
        }
        catch
        {
            // ignored; shutdown log flush must never throw
        }
    }

    internal static void ClearLog()
    {
        try
        {
            if (File.Exists(ScanLogPath))
                File.Delete(ScanLogPath);
            if (File.Exists(SteamLogPath))
                File.Delete(SteamLogPath);
            if (File.Exists(UnlockerLogPath))
                File.Delete(UnlockerLogPath);
        }
        catch
        {
            // ignored
        }
    }

    internal static async Task Setup(Form form = null)
        => await Task.Run(() =>
        {
            MigrateLegacyDirectory(form);

            DirectoryPath.CreateDirectory();
            if (!AppInfoVersionPath.FileExists() ||
                !Version.TryParse(AppInfoVersionPath.ReadFile(), out Version version) ||
                version < MinimumAppInfoVersion)
            {
                AppInfoPath.DeleteDirectory();
                AppInfoPath.CreateDirectory();
                AppInfoVersionPath.WriteFile(Program.VersionBase);
            }

            CooldownPath.CreateDirectory();
            CachePath.CreateDirectory();
            if (OldProgramChoicesPath.FileExists())
                OldProgramChoicesPath.DeleteFile();
            MigrateOldPath(OldProgramChoicesJsonPath, ProgramChoicesPath);
            MigrateOldPath(OldKoaloaderProxyChoicesPath, KoaloaderProxyChoicesPath);
            MigrateOldPath(OldExtraProtectionChoicesPath, ExtraProtectionChoicesPath);
            LogsPath.CreateDirectory();
            MigrateOldPath(DirectoryPath + @"\game-scan.log", ScanLogPath);
            MigrateOldPath(DirectoryPath + @"\cream-steam.log", SteamLogPath);
            MigrateOldPath(DirectoryPath + @"\" + LegacyBrandName + ".log", AppLogPath);
            MigrateOldPath(LogsPath + @"\" + LegacyBrandName + ".log", AppLogPath);
            MigrateOldPath(DirectoryPath + @"\" + PreviousBrandName + ".log", AppLogPath);
            MigrateOldPath(LogsPath + @"\" + PreviousBrandName + ".log", AppLogPath);
            MigrateOldPath(DirectoryPath + @"\unlocker.log", UnlockerLogPath);

            // cleanup legacy paths no longer used
            string oldCooldown = DirectoryPath + @"\cooldown";
            try { if (Directory.Exists(oldCooldown)) Directory.Delete(oldCooldown, true); } catch { }
        });

    private static void MigrateLegacyDirectory(Form form)
    {
        if (!DirectoryPath.DirectoryExists() && DirectoryPathPreviousBrand.DirectoryExists())
            DirectoryPathPreviousBrand.MoveDirectory(DirectoryPath, true, form);

        if (!DirectoryPath.DirectoryExists() && DirectoryPathLegacyBrand.DirectoryExists())
            DirectoryPathLegacyBrand.MoveDirectory(DirectoryPath, true, form);

        if (!DirectoryPathOld.DirectoryExists())
            return;

        string backupPath = DirectoryPath + ".bak";

        // A leftover backup means an earlier migration was interrupted after the destination was
        // moved aside; restore it before retrying so the destination is never lost.
        if (backupPath.DirectoryExists())
        {
            DirectoryPath.DeleteDirectory();
            backupPath.MoveDirectory(DirectoryPath);
        }

        // Preserve the existing destination instead of destroying it, then only migrate once the
        // destination is free.
        if (DirectoryPath.DirectoryExists())
            DirectoryPath.MoveDirectory(backupPath);
        if (DirectoryPath.DirectoryExists())
            return;

        DirectoryPathOld.MoveDirectory(DirectoryPath, true, form);

        if (DirectoryPathOld.DirectoryExists())
        {
            // The migration did not complete; restore the previous destination.
            DirectoryPath.DeleteDirectory();
            backupPath.MoveDirectory(DirectoryPath);
        }
        else
        {
            // The migration completed; the superseded destination is no longer needed.
            backupPath.DeleteDirectory();
        }
    }

    private static void MigrateOldPath(string oldPath, string newPath)
    {
        if (!oldPath.FileExists())
            return;
        if (newPath.FileExists())
        {
            oldPath.DeleteFile();
            return;
        }
        try
        {
            string content = oldPath.ReadFile();
            newPath.WriteFile(content);
            oldPath.DeleteFile();
            Log.Info($"Migrated {Path.GetFileName(oldPath)} -> {Path.GetFileName(newPath)}");
        }
        catch
        {
            // ignored; migration failure must not crash the application
        }
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, DateTime> CooldownCache = new();

    internal static void InvalidateCooldown(string identifier)
    {
        if (string.IsNullOrWhiteSpace(identifier))
            return;
        _ = CooldownCache.TryRemove(identifier, out _);
        _ = CooldownCache.TryRemove(identifier + ".cmd", out _);
    }

    internal static void ClearCooldownCache() => CooldownCache.Clear();

    internal static bool CheckCooldown(string identifier, int cooldown)
    {
        DateTime now = DateTime.UtcNow;

        if (CooldownCache.TryGetValue(identifier, out DateTime cached) &&
            (now - cached).TotalSeconds <= cooldown)
            return false;

        DateTime? lastCheck = GetCooldown(identifier);
        DateTime effective = lastCheck ?? now;
        bool cooldownOver = (now - effective).TotalSeconds > cooldown;

        if (CooldownCache.Count >= 2048)
            CooldownCache.Clear();
        CooldownCache[identifier] = now;

        if (cooldownOver || now == effective)
            SetCooldown(identifier, now);

        return cooldownOver;
    }

    internal static bool TryParseCooldownUtc(string text, out DateTime cooldownUtc)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            cooldownUtc = default;
            return false;
        }

        return DateTime.TryParse(
            text,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out cooldownUtc);
    }

    private static DateTime? GetCooldown(string identifier)
    {
        if (!CooldownPath.DirectoryExists())
            return null;
        string cooldownFile = CooldownPath + @$"\{identifier}.txt";
        if (!cooldownFile.FileExists())
            return null;
        try
        {
            if (TryParseCooldownUtc(cooldownFile.ReadFile(), out DateTime cooldown))
                return cooldown;
        }
        catch
        {
            // ignored
        }

        return null;
    }

    private static void SetCooldown(string identifier, DateTime time)
    {
        CooldownPath.CreateDirectory();
        string cooldownFile = CooldownPath + @$"\{identifier}.txt";
        try
        {
            cooldownFile.WriteFile(time.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
        }
        catch
        {
            // ignored
        }
    }

    internal static IEnumerable<(Platform platform, string id)> ReadProgramChoices()
    {
        if (ProgramChoicesPath.FileExists())
            try
            {
                if (JsonConvert.DeserializeObject<List<(Platform platform, string id)>>(
                        ProgramChoicesPath.ReadFile()) is { } choices)
                    return choices;
            }
            catch (Exception e)
            {
                Log.Warn($"[ProgramData] Failed to read program choices: {e.Message}");
            }

        return [];
    }

    internal static void WriteProgramChoices(IEnumerable<(Platform platform, string id)> choices)
    {
        try
        {
            if (choices is null || !choices.Any())
                ProgramChoicesPath.DeleteFile();
            else
                ProgramChoicesPath.WriteFileAtomic(JsonConvert.SerializeObject(choices));
        }
        catch (Exception e)
        {
            Log.Warn($"[ProgramData] Failed to write program choices: {e.Message}");
        }
    }

    internal static IEnumerable<(Platform platform, string id, string proxy, ProxyKind kind, bool enabled)>
        ReadProxyChoices()
    {
        if (!KoaloaderProxyChoicesPath.FileExists())
            return [];

        try
        {
            if (JsonConvert.DeserializeObject(KoaloaderProxyChoicesPath.ReadFile()) is not JArray array)
                return [];

            List<(Platform platform, string id, string proxy, ProxyKind kind, bool enabled)> choices = [];
            foreach (JToken token in array)
            {
                if (token is not JObject entry)
                    continue;

                if (!TryGetPlatform(entry["Item1"], out Platform platform))
                    continue;

                string id = entry["Item2"]?.ToString();
                if (string.IsNullOrWhiteSpace(id))
                    continue;

                string proxy = entry["Item3"]?.ToString();
                bool enabled = entry["Item4"]?.ToObject<bool>() ?? false;

                ProxyKind kind = ProxyKind.Native;
                if (entry["Item5"] is { } kindToken && TryGetProxyKind(kindToken, out ProxyKind parsedKind))
                    kind = parsedKind;

                choices.Add((platform, id, proxy, kind, enabled));
            }

            return choices;
        }
        catch (Exception e)
        {
            Log.Warn($"[ProgramData] Failed to read proxy choices: {e.Message}");
        }

        return [];
    }

    private static bool TryGetPlatform(JToken token, out Platform platform)
    {
        platform = default;
        if (token is null || token.Type == JTokenType.Null)
            return false;
        string text = token.ToString();
        if (Enum.TryParse(text, true, out platform) && Enum.IsDefined(platform))
            return true;
        if (int.TryParse(text, out int value) && Enum.IsDefined(typeof(Platform), value))
        {
            platform = (Platform)value;
            return true;
        }

        return false;
    }

    private static bool TryGetProxyKind(JToken token, out ProxyKind kind)
    {
        kind = ProxyKind.Native;
        if (token is null || token.Type == JTokenType.Null)
            return false;
        string text = token.ToString();
        if (Enum.TryParse(text, true, out kind) && Enum.IsDefined(kind))
            return true;
        if (int.TryParse(text, out int value) && Enum.IsDefined(typeof(ProxyKind), value))
        {
            kind = (ProxyKind)value;
            return true;
        }

        return false;
    }

    internal static void WriteProxyChoices(
        IEnumerable<(Platform platform, string id, string proxy, ProxyKind kind, bool enabled)> choices)
    {
        try
        {
            if (choices is null || !choices.Any())
                KoaloaderProxyChoicesPath.DeleteFile();
            else
            {
                JArray array = [];
                foreach ((Platform platform, string id, string proxy, ProxyKind kind, bool enabled) in choices)
                    array.Add(new JObject
                    {
                        ["Item1"] = (int)platform,
                        ["Item2"] = id,
                        ["Item3"] = proxy,
                        ["Item4"] = enabled,
                        ["Item5"] = (int)kind
                    });
                KoaloaderProxyChoicesPath.WriteFileAtomic(array.ToString(Formatting.Indented));
            }
        }
        catch (Exception e)
        {
            Log.Warn($"[ProgramData] Failed to write proxy choices: {e.Message}");
        }
    }

    internal static IEnumerable<(Platform platform, string id)> ReadExtraProtectionChoices()
    {
        if (ExtraProtectionChoicesPath.FileExists())
            try
            {
                if (JsonConvert.DeserializeObject<IEnumerable<(Platform platform, string id)>>(
                        ExtraProtectionChoicesPath.ReadFile()) is { } choices)
                    return choices;
            }
            catch (Exception e)
            {
                Log.Warn($"[ProgramData] Failed to read extra protection choices: {e.Message}");
            }

        return [];
    }

    internal static void WriteExtraProtectionChoices(IEnumerable<(Platform platform, string id)> choices)
    {
        try
        {
            if (choices is null || !choices.Any())
                ExtraProtectionChoicesPath.DeleteFile();
            else
                ExtraProtectionChoicesPath.WriteFileAtomic(JsonConvert.SerializeObject(choices));
        }
        catch (Exception e)
        {
            Log.Warn($"[ProgramData] Failed to write extra protection choices: {e.Message}");
        }
    }

    internal static List<InstalledGameRecord> ReadInstalledGames()
    {
        if (InstalledGamesPath.FileExists())
            try
            {
                if (JsonConvert.DeserializeObject<List<InstalledGameRecord>>(InstalledGamesPath.ReadFile()) is
                    { } records)
                    return records;
            }
            catch (Exception e)
            {
                Log.Warn($"[ProgramData] Failed to read installed games: {e.Message}");
            }

        return [];
    }

    internal static void WriteInstalledGames(IEnumerable<InstalledGameRecord> records)
    {
        try
        {
            List<InstalledGameRecord> list = records?.ToList() ?? [];
            if (list.Count == 0)
                InstalledGamesPath.DeleteFile();
            else
                InstalledGamesPath.WriteFileAtomic(JsonConvert.SerializeObject(list, Formatting.Indented));
        }
        catch (Exception e)
        {
            Log.Warn($"[ProgramData] Failed to write installed games: {e.Message}");
        }
    }

    internal static void UpsertInstalledGame(InstalledGameRecord record)
    {
        List<InstalledGameRecord> records = ReadInstalledGames();
        _ = records.RemoveAll(r => r.Platform == record.Platform && r.Id == record.Id);
        records.Add(record);
        WriteInstalledGames(records);
    }

    internal static void RemoveInstalledGame(Platform platform, string id)
    {
        List<InstalledGameRecord> records = ReadInstalledGames();
        if (records.RemoveAll(r => r.Platform == platform && r.Id == id) > 0)
            WriteInstalledGames(records);
    }

    internal static SettingsModel LoadSettings()
    {
        if (!SettingsPath.FileExists())
            return new SettingsModel();

        try
        {
            if (JsonConvert.DeserializeObject<SettingsModel>(SettingsPath.ReadFile()) is SettingsModel settings)
                return settings;
        }
        catch (Exception e)
        {
            Log.Warn($"[ProgramData] Failed to load settings: {e.Message}");
        }

        return new SettingsModel();
    }

    internal static void SaveSettings(SettingsModel settings)
    {
        try
        {
            SettingsPath.WriteFileAtomic(JsonConvert.SerializeObject(settings, Formatting.Indented));
        }
        catch (Exception e)
        {
            Log.Warn($"[ProgramData] Failed to save settings: {e.Message}");
        }
    }

    internal static List<CustomGameRecord> ReadCustomGames()
    {
        if (CustomGamesPath.FileExists())
            try
            {
                if (JsonConvert.DeserializeObject<List<CustomGameRecord>>(CustomGamesPath.ReadFile()) is { } records)
                    return records;
            }
            catch (Exception e)
            {
                Log.Warn($"[ProgramData] Failed to read custom games: {e.Message}");
            }

        return [];
    }

    internal static void WriteCustomGames(IEnumerable<CustomGameRecord> records)
    {
        try
        {
            List<CustomGameRecord> list = records?.ToList() ?? [];
            if (list.Count == 0)
                CustomGamesPath.DeleteFile();
            else
                CustomGamesPath.WriteFileAtomic(JsonConvert.SerializeObject(list, Formatting.Indented));
        }
        catch (Exception e)
        {
            Log.Warn($"[ProgramData] Failed to write custom games: {e.Message}");
        }
    }

    internal static void UpsertCustomGame(CustomGameRecord record)
    {
        List<CustomGameRecord> records = ReadCustomGames();
        _ = records.RemoveAll(r =>
            r.Platform == record.Platform && r.Id == record.Id ||
            string.Equals(r.RootDirectory, record.RootDirectory, StringComparison.OrdinalIgnoreCase));
        records.Add(record);
        WriteCustomGames(records);
    }

    internal static bool RemoveCustomGame(Platform platform, string id)
    {
        List<CustomGameRecord> records = ReadCustomGames();
        int removed = records.RemoveAll(r => r.Platform == platform && r.Id == id);
        if (removed > 0)
            WriteCustomGames(records);
        return removed > 0;
    }

    internal static bool IsCustomGame(Platform platform, string id)
        => id is not null && (id.StartsWith("custom_", StringComparison.OrdinalIgnoreCase)
                              || ReadCustomGames().Any(r => r.Platform == platform && r.Id == id));

    internal static ProfilePackage BuildProfilePackage() => new()
    {
        SchemaVersion = 1,
        ExportedBy = $"{Program.Name} v{Program.Version}",
        ExportedAtUtc = DateTime.UtcNow,
        Settings = Program.AppSettings ?? LoadSettings(),
        InstalledGames = ReadInstalledGames(),
        ProgramChoices = ReadProgramChoices()
            .Select(c => new PlatformIdDto { Platform = c.platform, Id = c.id }).ToList(),
        ProxyChoices = ReadProxyChoices()
            .Select(c => new ProxyChoiceDto
            {
                Platform = c.platform,
                Id = c.id,
                Proxy = c.proxy,
                Kind = c.kind,
                Enabled = c.enabled
            }).ToList(),
        ExtraProtectionChoices = ReadExtraProtectionChoices()
            .Select(c => new PlatformIdDto { Platform = c.platform, Id = c.id }).ToList(),
        CustomGames = ReadCustomGames()
    };

    internal static string ExportProfileJson()
        => JsonConvert.SerializeObject(BuildProfilePackage(), Formatting.Indented);

    internal static bool TryParseProfilePackage(string json, out ProfilePackage package, out string error)
    {
        package = null;
        error = null;
        if (string.IsNullOrWhiteSpace(json))
        {
            error = L.Get("The selected profile file is empty.", "El archivo de perfil seleccionado está vacío.");
            return false;
        }

        try
        {
            JObject raw = JObject.Parse(json);
            if (raw["SchemaVersion"] is null && raw["Settings"] is null && raw["InstalledGames"] is null)
            {
                error = L.Get("The file is not a valid ElPrimoUnlocker profile.",
                    "El archivo no es un perfil válido de ElPrimoUnlocker.");
                return false;
            }

            package = raw.ToObject<ProfilePackage>();
            if (package is null)
            {
                error = L.Get("Could not deserialize profile contents.",
                    "No se pudo leer el contenido del perfil.");
                return false;
            }

            return true;
        }
        catch (Exception e)
        {
            error = e.Message;
            return false;
        }
    }

    internal static bool TryImportProfileJson(string json, out string error)
    {
        if (!TryParseProfilePackage(json, out ProfilePackage package, out error))
            return false;

        try
        {
            CachePath.CreateDirectory();
            if (package.Settings is not null)
            {
                Program.AppSettings = package.Settings;
                SaveSettings(package.Settings);
            }

            WriteInstalledGames(package.InstalledGames ?? []);
            WriteProgramChoices((package.ProgramChoices ?? [])
                .Where(c => !string.IsNullOrWhiteSpace(c.Id))
                .Select(c => (c.Platform, c.Id)));
            WriteProxyChoices((package.ProxyChoices ?? [])
                .Where(c => !string.IsNullOrWhiteSpace(c.Id))
                .Select(c => (c.Platform, c.Id, c.Proxy, c.Kind, c.Enabled)));
            WriteExtraProtectionChoices((package.ExtraProtectionChoices ?? [])
                .Where(c => !string.IsNullOrWhiteSpace(c.Id))
                .Select(c => (c.Platform, c.Id)));
            WriteCustomGames(package.CustomGames ?? []);
            return true;
        }
        catch (Exception e)
        {
            error = e.Message;
            Log.Warn($"[ProgramData] Failed to import profile: {e.Message}");
            return false;
        }
    }
}