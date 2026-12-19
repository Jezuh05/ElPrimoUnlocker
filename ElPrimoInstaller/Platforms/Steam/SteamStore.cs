using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System;
using ElPrimoInstaller.Utility;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace ElPrimoInstaller.Platforms.Steam;

internal static class SteamStore
{
    private const int CooldownGame = 600;
    private const int CooldownDlc = 1200;
    private const int StoreApiConcurrency = 8;
    private static readonly SemaphoreSlim StoreApiGate = new(StoreApiConcurrency, StoreApiConcurrency);

    private static string FormatErrorLog(int attempts, string appId, string gameName, bool isDlc, string reason, 
        string parentGameName = null, string parentGameAppId = null)
    {
        if (isDlc && parentGameName != null && parentGameAppId != null)
        {
            return $"[SteamQuery][Attempt {attempts}][FAILED]\n" +
                   $"BaseGame: \"{parentGameName}\" ({parentGameAppId})\n" +
                   $"DLC: \"{gameName}\" ({appId})\n" +
                   $"Type: DLC\n" +
                   $"Reason: {reason}\n" +
                   "-------";
        }

        string type = isDlc ? "DLC" : "Game";
        return $"[SteamQuery][Attempt {attempts}][FAILED] AppId: {appId} | Name: \"{gameName}\" | Type: {type} | Reason: {reason}";
    }

    internal static async Task<HashSet<string>> ParseDlcAppIds(StoreAppData storeAppData)
        => await Task.Run(() =>
        {
            HashSet<string> dlcIds = new();
            if (storeAppData?.DLC is null)
                return dlcIds;
            foreach (string dlcId in from appId in storeAppData.DLC
                     where appId > 0
                     select appId.ToString(CultureInfo.InvariantCulture))
                _ = dlcIds.Add(dlcId);
            return dlcIds;
        });

    internal static async Task<StoreAppData> QueryStoreAPI(string appId, bool isDlc = false, int attempts = 0, string parentGameName = null, string parentGameAppId = null)
    {
        string gameName = "Unknown";
        while (!Program.Canceled)
        {
            attempts++;
            string cacheFile = ProgramData.AppInfoPath + @$"\{appId}.json";
            bool cachedExists = cacheFile.FileExists();
            if (!cachedExists || ProgramData.CheckCooldown(appId, isDlc ? CooldownDlc : CooldownGame))
            {
                string response;
                bool permanentFailure;
                await StoreApiGate.WaitAsync();
                try
                {
                    (response, permanentFailure) =
                        await HttpClientManager.EnsureGet($"https://store.steampowered.com/api/appdetails?appids={appId}");
                }
                finally
                {
                    _ = StoreApiGate.Release();
                }
                if (permanentFailure)
                {
                    ProgramData.Log.Info(
                        "[SteamAPI] " + FormatErrorLog(attempts, appId, gameName, isDlc, "Permanent failure, aborting retries", parentGameName, parentGameAppId), LogDestination.Steam);
                    return null;
                }
                if (response is not null)
                {
                    Dictionary<string, JToken> apps = null;
                    try
                    {
                        apps = JsonConvert.DeserializeObject<Dictionary<string, JToken>>(response);
                    }
                    catch (Exception e)
                    {
                        ProgramData.Log.Info(
                            "[SteamAPI] " + FormatErrorLog(attempts, appId, gameName, isDlc, $"Invalid JSON envelope ({e.Message})", parentGameName, parentGameAppId), LogDestination.Steam);
                    }
                    if (apps is not null)
                        foreach (KeyValuePair<string, JToken> app in apps)
                            try
                            {
                                StoreAppDetails storeAppDetails = app.Value?.ToObject<StoreAppDetails>();
                                if (storeAppDetails is not null)
                                {
                                    StoreAppData data = storeAppDetails.Data;
                                    if (data?.Name is not null)
                                        gameName = data.Name;

                                    if (!storeAppDetails.Success)
                                    {
                                        ProgramData.Log.Info(
                                            "[SteamAPI] " + FormatErrorLog(attempts, appId, gameName, isDlc, "Query unsuccessful", parentGameName, parentGameAppId), LogDestination.Steam);
                                        if (data is null)
                                            return null;
                                    }

                                    if (data is not null)
                                    {
                                        try
                                        {
                                            cacheFile.WriteFile(JsonConvert.SerializeObject(data, Formatting.Indented));
                                        }
                                        catch (Exception e)
                                        {
                                            ProgramData.Log.Info(
                                                "[SteamAPI] " + FormatErrorLog(attempts, appId, gameName, isDlc, $"Unsuccessful serialization ({e.Message})", parentGameName, parentGameAppId), LogDestination.Steam);
                                        }
                                        return data;
                                    }
                                    ProgramData.Log.Info(
                                        "[SteamAPI] " + FormatErrorLog(attempts, appId, gameName, isDlc, "Response data null", parentGameName, parentGameAppId), LogDestination.Steam);
                                }
else
                                    {
                                        ProgramData.Log.Info(
                                            "[SteamAPI] " + FormatErrorLog(attempts, appId, gameName, isDlc, "Response details null", parentGameName, parentGameAppId), LogDestination.Steam);
                                    }
                            }
catch (Exception e)
                                {
                                    ProgramData.Log.Info(
                                        "[SteamAPI] " + FormatErrorLog(attempts, appId, gameName, isDlc, $"Unsuccessful deserialization ({e.Message})", parentGameName, parentGameAppId), LogDestination.Steam);
                                }
else
                            {
                                ProgramData.Log.Info(
                                    "[SteamAPI] " + FormatErrorLog(attempts, appId, gameName, isDlc, "Response deserialization null", parentGameName, parentGameAppId), LogDestination.Steam);
                            }
                }
                else
                {
                    ProgramData.Log.Info(
                        "[SteamAPI] " + FormatErrorLog(attempts, appId, gameName, isDlc, "Null or empty response", parentGameName, parentGameAppId), LogDestination.Steam);
                }
            }

            if (cachedExists)
                try
                {
                    return JsonConvert.DeserializeObject<StoreAppData>(cacheFile.ReadFile());
                }
                catch
                {
                    cacheFile.DeleteFile();
                }

            if (isDlc)
                break;
            if (attempts > 3)
            {
                ProgramData.Log.Info(
                    "[SteamAPI] " + FormatErrorLog(attempts, appId, gameName, isDlc, "Maximum retry attempts exceeded (3)", parentGameName, parentGameAppId), LogDestination.Steam);
                break;
            }

            int delayMs = Math.Min(1000 * (int)Math.Pow(2, attempts - 1), 10000);
            await Task.Delay(delayMs + Random.Shared.Next(0, 1000));
        }

        return null;
    }
}