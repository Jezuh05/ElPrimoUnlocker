using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ElPrimoUnlocker.Utility;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using SteamKit2;

namespace ElPrimoUnlocker.Platforms.Steam;

/// <summary>
/// Read-only in-memory Steam PICS metadata client powered by SteamKit2 (anonymous session).
/// Queries public AppInfo (common, extended, depots metadata) directly in memory without spawning steamcmd.exe.
/// </summary>
internal static class SteamPicsClient
{
    private const int CooldownGame = 600;
    private const int CooldownDlc = 1200;
    private const int BatchSize = 50;
    private const int MaxConsecutiveFailures = 2;
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan QueryTimeout = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan CircuitBreakDuration = TimeSpan.FromMinutes(5);

    private static readonly SemaphoreSlim SessionLock = new(1, 1);
    private static readonly SemaphoreSlim QueryGate = new(4, 4);

    private static readonly ConcurrentDictionary<uint, CmdAppData> MemoryCache = new();
    private static readonly ConcurrentDictionary<uint, byte> KnownUnknownApps = new();

    private static int _consecutiveFailures;
    private static long _circuitOpenUntilTicks;

    internal static bool IsCircuitOpen =>
        Interlocked.Read(ref _circuitOpenUntilTicks) > DateTime.UtcNow.Ticks;

    internal static void RecordFailureForCircuitBreaker(string reason)
    {
        int failures = Interlocked.Increment(ref _consecutiveFailures);
        if (failures >= MaxConsecutiveFailures)
        {
            long openUntil = DateTime.UtcNow.Add(CircuitBreakDuration).Ticks;
            Interlocked.Exchange(ref _circuitOpenUntilTicks, openUntil);
            ProgramData.Log.Warn(
                $"[SteamKit2] PICS unavailable ({reason}). Pausing SteamKit2 for {(int)CircuitBreakDuration.TotalMinutes} min and falling back cleanly to WebAPI/SteamCMD.");
        }
    }

    internal static void RecordSuccessForCircuitBreaker()
    {
        Interlocked.Exchange(ref _consecutiveFailures, 0);
        Interlocked.Exchange(ref _circuitOpenUntilTicks, 0);
    }

    internal static void ResetCircuitBreaker()
    {
        Interlocked.Exchange(ref _consecutiveFailures, 0);
        Interlocked.Exchange(ref _circuitOpenUntilTicks, 0);
    }

    private static SteamClient _steamClient;
    private static CallbackManager _callbackManager;
    private static SteamUser _steamUser;
    private static SteamApps _steamApps;
    private static CancellationTokenSource _pumpCts;
    private static TaskCompletionSource<bool> _loggedOnTcs;
    private static volatile bool _isLoggedOn;

    internal enum PicsLookupOutcome
    {
        Success,
        NotFoundOrRestricted,
        ConnectionFailed
    }

    internal static async Task<(PicsLookupOutcome outcome, CmdAppData data)> TryQueryAppAsync(string appId, bool isDlc = false)
    {
        if (Program.Canceled || !uint.TryParse(appId, out uint id) || id == 0)
            return (PicsLookupOutcome.NotFoundOrRestricted, null);

        string cacheFile = ProgramData.AppInfoPath + @$"\{appId}.cmd.json";
        bool cachedExists = cacheFile.FileExists();

        if (cachedExists && !ProgramData.CheckCooldown(appId + ".cmd", isDlc ? CooldownDlc : CooldownGame))
        {
            CmdAppData cached = TryReadCachedFile(cacheFile);
            if (cached is not null)
            {
                MemoryCache[id] = cached;
                return (PicsLookupOutcome.Success, cached);
            }
        }

        if (MemoryCache.TryGetValue(id, out CmdAppData memCached))
            return (PicsLookupOutcome.Success, memCached);

        if (KnownUnknownApps.ContainsKey(id))
            return (PicsLookupOutcome.NotFoundOrRestricted, null);

        if (IsCircuitOpen)
        {
            if (cachedExists)
            {
                CmdAppData stale = TryReadCachedFile(cacheFile);
                if (stale is not null)
                    return (PicsLookupOutcome.Success, stale);
            }
            return (PicsLookupOutcome.ConnectionFailed, null);
        }

        Dictionary<uint, (PicsLookupOutcome outcome, CmdAppData data)> batchResult = await QueryBatchInternalAsync([id], isDlc);
        if (batchResult.TryGetValue(id, out (PicsLookupOutcome outcome, CmdAppData data) single))
            return single;

        if (cachedExists)
        {
            CmdAppData fallback = TryReadCachedFile(cacheFile);
            if (fallback is not null)
                return (PicsLookupOutcome.Success, fallback);
        }

        return (PicsLookupOutcome.ConnectionFailed, null);
    }

    /// <summary>
    /// Prefetches PICS AppInfo for many AppIDs (e.g. all DLCs of a game) in batched Steam network packets,
    /// populating both the in-memory cache and disk .cmd.json cache in a fraction of a second.
    /// </summary>
    internal static async Task PrefetchAppsAsync(IEnumerable<string> appIds, bool isDlc = true)
    {
        if (Program.Canceled || appIds is null || IsCircuitOpen)
            return;

        try
        {
            List<uint> toQuery = [];
            foreach (string rawId in appIds)
            {
                if (!uint.TryParse(rawId, out uint id) || id == 0)
                    continue;
                if (MemoryCache.ContainsKey(id) || KnownUnknownApps.ContainsKey(id))
                    continue;

                string cacheFile = ProgramData.AppInfoPath + @$"\{rawId}.cmd.json";
                if (cacheFile.FileExists() && !ProgramData.CheckCooldown(rawId + ".cmd", isDlc ? CooldownDlc : CooldownGame))
                {
                    CmdAppData cached = TryReadCachedFile(cacheFile);
                    if (cached is not null)
                    {
                        MemoryCache[id] = cached;
                        continue;
                    }
                }

                toQuery.Add(id);
            }

            if (toQuery.Count == 0)
                return;

            for (int i = 0; i < toQuery.Count && !Program.Canceled && !IsCircuitOpen; i += BatchSize)
            {
                List<uint> chunk = toQuery.GetRange(i, Math.Min(BatchSize, toQuery.Count - i));
                _ = await QueryBatchInternalAsync(chunk, isDlc);
            }
        }
        catch (Exception e)
        {
            ProgramData.Log.Warn($"[SteamKit2] Prefetch error; continuing via fallback: {e.Message}");
            RecordFailureForCircuitBreaker(e.Message);
        }
    }

    private static async Task<Dictionary<uint, (PicsLookupOutcome outcome, CmdAppData data)>> QueryBatchInternalAsync(
        List<uint> appIds, bool isDlc)
    {
        Dictionary<uint, (PicsLookupOutcome outcome, CmdAppData data)> results = new(appIds.Count);
        if (appIds.Count == 0 || Program.Canceled)
            return results;

        if (IsCircuitOpen || !await EnsureConnectedAsync())
        {
            foreach (uint id in appIds)
                results[id] = (PicsLookupOutcome.ConnectionFailed, null);
            return results;
        }

        await QueryGate.WaitAsync();
        try
        {
            SteamApps apps = _steamApps;
            if (apps is null || !_isLoggedOn)
            {
                foreach (uint id in appIds)
                    results[id] = (PicsLookupOutcome.ConnectionFailed, null);
                return results;
            }

            using CancellationTokenSource timeoutCts = new(QueryTimeout);

            SteamApps.PICSTokensCallback tokensCallback =
                await apps.PICSGetAccessTokens(appIds, []).ToTask().WaitAsync(timeoutCts.Token);

            List<SteamApps.PICSRequest> requests = new(appIds.Count);
            foreach (uint id in appIds)
            {
                ulong token = tokensCallback.AppTokens.TryGetValue(id, out ulong t) ? t : 0UL;
                requests.Add(new SteamApps.PICSRequest(id, token));
            }

            AsyncJobMultiple<SteamApps.PICSProductInfoCallback>.ResultSet productSet =
                await apps.PICSGetProductInfo(requests, []).ToTask().WaitAsync(timeoutCts.Token);

            if (productSet.Results is not null)
            {
                foreach (SteamApps.PICSProductInfoCallback callback in productSet.Results)
                {
                    foreach (uint unknownId in callback.UnknownApps)
                    {
                        KnownUnknownApps[unknownId] = 1;
                        results[unknownId] = (PicsLookupOutcome.NotFoundOrRestricted, null);
                    }

                    foreach ((uint id, SteamApps.PICSProductInfoCallback.PICSProductInfo appInfo) in callback.Apps)
                    {
                        CmdAppData parsed = ConvertKeyValueToCmdAppData(appInfo.KeyValues);
                        if (parsed?.Common?.Name is not null)
                        {
                            if (MemoryCache.Count >= 4096)
                                MemoryCache.Clear();
                            MemoryCache[id] = parsed;
                            results[id] = (PicsLookupOutcome.Success, parsed);

                            try
                            {
                                string cacheFile = ProgramData.AppInfoPath + @$"\{id}.cmd.json";
                                cacheFile.WriteFileAtomic(JsonConvert.SerializeObject(parsed, Formatting.Indented));
                            }
                            catch (Exception e)
                            {
                                ProgramData.Log.Info($"[SteamKit2] Failed to cache PICS data for {id}: {e.Message}", LogDestination.Steam);
                            }
                        }
                        else
                        {
                            KnownUnknownApps[id] = 1;
                            results[id] = (PicsLookupOutcome.NotFoundOrRestricted, null);
                            ProgramData.Log.Info($"[SteamKit2] App {id}{(isDlc ? " (DLC)" : "")} has no public common metadata in PICS", LogDestination.Steam);
                        }
                    }
                }
            }

            foreach (uint id in appIds)
                if (!results.ContainsKey(id))
                    results[id] = (PicsLookupOutcome.NotFoundOrRestricted, null);

            RecordSuccessForCircuitBreaker();
            return results;
        }
        catch (Exception e)
        {
            ProgramData.Log.Info($"[SteamKit2] PICS batch query error ({appIds.Count} apps): {e.Message}", LogDestination.Steam);
            RecordFailureForCircuitBreaker(e.Message);
            foreach (uint id in appIds)
                if (!results.ContainsKey(id))
                    results[id] = (PicsLookupOutcome.ConnectionFailed, null);
            return results;
        }
        finally
        {
            _ = QueryGate.Release();
        }
    }

    internal static CmdAppData ConvertKeyValueToCmdAppData(KeyValue root)
    {
        if (root is null)
            return null;

        JToken token = ConvertKeyValueNode(root);
        return token?.ToObject<CmdAppData>();
    }

    private static JToken ConvertKeyValueNode(KeyValue node)
    {
        if (node.Children is null || node.Children.Count == 0)
            return node.Value is not null ? new JValue(node.Value) : JValue.CreateNull();

        JObject obj = new();
        foreach (KeyValue child in node.Children)
        {
            if (string.IsNullOrEmpty(child.Name))
                continue;
            obj[child.Name] = ConvertKeyValueNode(child);
        }

        return obj;
    }

    private static CmdAppData TryReadCachedFile(string cacheFile)
    {
        try
        {
            return JsonConvert.DeserializeObject<CmdAppData>(cacheFile.ReadFile());
        }
        catch
        {
            cacheFile.DeleteFile();
            return null;
        }
    }

    private static async Task<bool> EnsureConnectedAsync()
    {
        if (_isLoggedOn && _steamClient is { IsConnected: true })
            return true;

        await SessionLock.WaitAsync();
        try
        {
            if (_isLoggedOn && _steamClient is { IsConnected: true })
                return true;

            DisconnectInternal();

            _steamClient = new SteamClient();
            _callbackManager = new CallbackManager(_steamClient);
            _steamUser = _steamClient.GetHandler<SteamUser>();
            _steamApps = _steamClient.GetHandler<SteamApps>();
            _loggedOnTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _pumpCts = new CancellationTokenSource();

            _ = _callbackManager.Subscribe<SteamClient.ConnectedCallback>(cb =>
            {
                try
                {
                    _steamUser?.LogOnAnonymous();
                }
                catch (Exception ex)
                {
                    _ = _loggedOnTcs?.TrySetException(ex);
                }
            });

            _ = _callbackManager.Subscribe<SteamClient.DisconnectedCallback>(cb =>
            {
                _isLoggedOn = false;
                _ = _loggedOnTcs?.TrySetResult(false);
            });

            _ = _callbackManager.Subscribe<SteamUser.LoggedOnCallback>(callback =>
            {
                if (callback.Result == EResult.OK)
                {
                    _isLoggedOn = true;
                    _ = _loggedOnTcs?.TrySetResult(true);
                }
                else
                {
                    _isLoggedOn = false;
                    _ = _loggedOnTcs?.TrySetResult(false);
                }
            });

            CancellationToken pumpToken = _pumpCts.Token;
            CallbackManager manager = _callbackManager;
            _ = Task.Run(() =>
            {
                while (!pumpToken.IsCancellationRequested)
                {
                    try
                    {
                        manager.RunWaitCallbacks(TimeSpan.FromMilliseconds(50));
                    }
                    catch
                    {
                        if (pumpToken.IsCancellationRequested)
                            break;
                    }
                }
            }, pumpToken);

            ProgramData.Log.Info("[SteamKit2] Connecting anonymously to Steam PICS...", LogDestination.Steam);
            _steamClient.Connect();

            Task completed = await Task.WhenAny(_loggedOnTcs.Task, Task.Delay(ConnectTimeout));
            if (completed == _loggedOnTcs.Task && await _loggedOnTcs.Task)
            {
                ProgramData.Log.Info("[SteamKit2] Connected anonymously to Steam PICS", LogDestination.Steam);
                RecordSuccessForCircuitBreaker();
                return true;
            }

            ProgramData.Log.Info("[SteamKit2] Timed out or failed connecting to Steam PICS; falling back to WebAPI/SteamCMD", LogDestination.Steam);
            RecordFailureForCircuitBreaker("connect timeout or logon rejected");
            DisconnectInternal();
            return false;
        }
        catch (Exception e)
        {
            ProgramData.Log.Info($"[SteamKit2] Connection exception: {e.Message}", LogDestination.Steam);
            RecordFailureForCircuitBreaker(e.Message);
            DisconnectInternal();
            return false;
        }
        finally
        {
            _ = SessionLock.Release();
        }
    }

    internal static void InvalidateApp(string appId)
    {
        if (uint.TryParse(appId, out uint id))
        {
            _ = MemoryCache.TryRemove(id, out _);
            _ = KnownUnknownApps.TryRemove(id, out _);
        }
    }

    internal static void ClearCache()
    {
        MemoryCache.Clear();
        KnownUnknownApps.Clear();
        ResetCircuitBreaker();
    }

    internal static void Disconnect()
    {
        SessionLock.Wait();
        try
        {
            DisconnectInternal();
        }
        finally
        {
            _ = SessionLock.Release();
        }
    }

    private static void DisconnectInternal()
    {
        _isLoggedOn = false;
        try { _pumpCts?.Cancel(); } catch { }
        try
        {
            if (_steamClient is { IsConnected: true })
                _steamClient.Disconnect();
        }
        catch
        {
            // ignored
        }
        try { _pumpCts?.Dispose(); } catch { }
        _pumpCts = null;
        _steamClient = null;
        _callbackManager = null;
        _steamUser = null;
        _steamApps = null;
    }
}
