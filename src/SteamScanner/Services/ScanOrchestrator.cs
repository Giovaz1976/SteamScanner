using SteamKit2;
using SteamScanner.Models;
using SteamScanner.Vdf;

namespace SteamScanner.Services;

public sealed class ScanResult
{
    public required List<GameEntry> Games { get; init; }
    public required List<SteamLibrary> Libraries { get; init; }
    public required string SteamInstallPath { get; init; }
}

/// <summary>
/// Runs a full scan: local libraries and installed games, the account's full owned-games list (if an
/// API key is given), and PICS (or offline appinfo.vdf) size estimates for whatever isn't installed.
/// Produces the merged inventory the UI binds to.
/// </summary>
public sealed class ScanOrchestrator
{
    private readonly OwnedGamesClient _ownedGamesClient;
    private readonly PicsCache _cache;

    public ScanOrchestrator(OwnedGamesClient? ownedGamesClient = null, PicsCache? cache = null)
    {
        _ownedGamesClient = ownedGamesClient ?? new OwnedGamesClient();
        _cache = cache ?? new PicsCache();
    }

    public async Task<ScanResult> ScanAsync(
        SteamAccount account, string? apiKey, IProgress<string>? progress, CancellationToken ct)
    {
        var steamInstallPath = SteamPaths.FindInstallPath()
            ?? throw new InvalidOperationException("No se encontró la instalación de Steam en este equipo.");

        progress?.Report("Leyendo bibliotecas locales...");
        var libraries = LocalLibraryScanner.GetLibraries(steamInstallPath);
        var installed = LocalLibraryScanner.GetInstalledGames(libraries);

        progress?.Report("Leyendo partidas guardadas locales...");
        var saves = UserDataScanner.GetSavesBytesByApp(steamInstallPath, account.AccountId);

        ct.ThrowIfCancellationRequested();

        var owned = new List<OwnedGame>();
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            progress?.Report("Consultando tu biblioteca de Steam en línea...");
            owned = await _ownedGamesClient.GetOwnedGamesAsync(apiKey, account.SteamId64, ct);
        }

        var ownedById = owned.ToDictionary(g => g.AppId);
        var ownedAppIds = new HashSet<uint>(ownedById.Keys);

        var allAppIds = new HashSet<uint>(ownedAppIds);
        allAppIds.UnionWith(installed.Keys);

        var needsSize = allAppIds.Where(id => !installed.ContainsKey(id)).ToHashSet();
        var sizeResults = await ResolveSizesAsync(steamInstallPath, needsSize, ownedAppIds, progress, ct);
        _cache.Save();

        var ownershipChecked = !string.IsNullOrWhiteSpace(apiKey);
        var games = BuildGameEntries(allAppIds, installed, ownedById, saves, sizeResults, ownershipChecked);

        progress?.Report("Listo.");
        return new ScanResult { Games = games, Libraries = libraries, SteamInstallPath = steamInstallPath };
    }

    private static List<GameEntry> BuildGameEntries(
        HashSet<uint> allAppIds,
        Dictionary<uint, InstalledGame> installed,
        Dictionary<uint, OwnedGame> ownedById,
        Dictionary<uint, long> saves,
        Dictionary<uint, DepotSizeCalculator.AppSizeResult> sizeResults,
        bool ownershipChecked)
    {
        var games = new List<GameEntry>(allAppIds.Count);

        foreach (var appId in allAppIds)
        {
            var installedGame = installed.GetValueOrDefault(appId);
            var ownedGame = ownedById.GetValueOrDefault(appId);
            var savesBytes = saves.GetValueOrDefault(appId);
            bool? isOwned = ownershipChecked ? ownedGame != null : null;
            var name = installedGame?.Name ?? ownedGame?.Name ?? $"appid_{appId}";

            if (installedGame != null)
            {
                games.Add(new GameEntry
                {
                    AppId = appId,
                    Name = name,
                    IsOwned = isOwned,
                    IsInstalled = true,
                    LibraryPath = installedGame.LibraryPath,
                    InstallDir = installedGame.InstallDir,
                    InstallBytes = installedGame.SizeOnDisk,
                    DownloadBytes = installedGame.SizeOnDisk,
                    SavesBytes = savesBytes,
                    SizeSource = SizeSource.Manifest,
                    PlaytimeMinutes = ownedGame?.PlaytimeMinutes ?? 0,
                });
                continue;
            }

            var sizeResult = sizeResults.GetValueOrDefault(appId, DepotSizeCalculator.AppSizeResult.Unknown);
            games.Add(new GameEntry
            {
                AppId = appId,
                Name = name,
                IsOwned = isOwned,
                IsInstalled = false,
                InstallBytes = sizeResult.InstallBytes,
                DownloadBytes = sizeResult.InstallBytes,
                SavesBytes = savesBytes,
                SizeSource = sizeResult.SizeSource,
                DepotBreakdown = sizeResult.DepotBreakdown.Count > 0 ? sizeResult.DepotBreakdown : null,
                PlaytimeMinutes = ownedGame?.PlaytimeMinutes ?? 0,
            });
        }

        return games;
    }

    /// <summary>
    /// Resolves install sizes for every app in <paramref name="needsSize"/>: live PICS first; if that
    /// fails outright (no connectivity, Steam PICS unreachable), the local appinfo.vdf cache; whatever
    /// is still missing falls back to this app's own saved cache from a previous successful scan.
    /// </summary>
    private async Task<Dictionary<uint, DepotSizeCalculator.AppSizeResult>> ResolveSizesAsync(
        string steamInstallPath, HashSet<uint> needsSize, HashSet<uint> ownedAppIds,
        IProgress<string>? progress, CancellationToken ct)
    {
        var results = new Dictionary<uint, DepotSizeCalculator.AppSizeResult>();
        if (needsSize.Count == 0)
        {
            return results;
        }

        var keyValuesByApp = new Dictionary<uint, KeyValue?>();
        string? liveFailureReason = null;

        progress?.Report($"Consultando PICS para {needsSize.Count} juego(s) no instalados...");
        try
        {
            await using var pics = new PicsSizeProvider();
            var firstPass = await pics.GetProductInfoAsync(needsSize, null, ct);
            foreach (var (id, r) in firstPass)
            {
                keyValuesByApp[id] = r.KeyValues;
            }

            foreach (var id in needsSize.Where(id => !firstPass.ContainsKey(id)))
            {
                keyValuesByApp[id] = null; // app id unknown to PICS entirely
            }

            // Depots that are "shared installs" point at another app's manifests (e.g. a redistributables
            // depot); fetch whichever of those we didn't already request, so their size can be resolved.
            var proxyTargets = CollectProxyTargets(keyValuesByApp.Values).Except(keyValuesByApp.Keys).ToHashSet();
            if (proxyTargets.Count > 0)
            {
                var secondPass = await pics.GetProductInfoAsync(proxyTargets, null, ct);
                foreach (var (id, r) in secondPass)
                {
                    keyValuesByApp[id] = r.KeyValues;
                }
            }
        }
        catch (SteamApiException ex)
        {
            liveFailureReason = ex.Message;
        }

        if (liveFailureReason != null)
        {
            progress?.Report($"PICS en línea no disponible ({liveFailureReason}); usando la caché local de Steam...");
            FillFromOfflineCache(steamInstallPath, needsSize, keyValuesByApp);
        }

        foreach (var appId in needsSize)
        {
            ct.ThrowIfCancellationRequested();

            var kv = keyValuesByApp.GetValueOrDefault(appId);
            if (kv != null)
            {
                var result = DepotSizeCalculator.Calculate(appId, kv, ownedAppIds, id => keyValuesByApp.GetValueOrDefault(id));
                results[appId] = result;
                _cache.Set(appId, changeNumber: 0, result);
                continue;
            }

            var cached = _cache.TryGet(appId);
            results[appId] = cached != null
                ? new DepotSizeCalculator.AppSizeResult(cached.InstallBytes, cached.SizeSource, cached.DepotBreakdown)
                : DepotSizeCalculator.AppSizeResult.Unknown;
        }

        return results;
    }

    private static void FillFromOfflineCache(string steamInstallPath, HashSet<uint> needsSize, Dictionary<uint, KeyValue?> keyValuesByApp)
    {
        var appInfoPath = SteamPaths.AppInfoCache(steamInstallPath);
        var offline = AppInfoCacheReader.ReadApps(appInfoPath, needsSize);
        foreach (var id in needsSize)
        {
            keyValuesByApp[id] = offline.GetValueOrDefault(id);
        }

        var proxyTargets = CollectProxyTargets(keyValuesByApp.Values).Except(keyValuesByApp.Keys).ToHashSet();
        if (proxyTargets.Count == 0)
        {
            return;
        }

        var offlineProxies = AppInfoCacheReader.ReadApps(appInfoPath, proxyTargets);
        foreach (var (id, kv) in offlineProxies)
        {
            keyValuesByApp[id] = kv;
        }
    }

    private static HashSet<uint> CollectProxyTargets(IEnumerable<KeyValue?> appInfos)
    {
        var targets = new HashSet<uint>();
        foreach (var depots in appInfos.Select(kv => kv?["depots"]).Where(d => d != null && d != KeyValue.Invalid))
        {
            foreach (var proxy in depots!.Children.Select(d => d["depotfromapp"].AsUnsignedInteger()).Where(id => id != 0))
            {
                targets.Add(proxy);
            }
        }

        return targets;
    }
}
