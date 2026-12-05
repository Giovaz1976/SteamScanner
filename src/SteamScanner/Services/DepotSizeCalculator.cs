using SteamKit2;
using SteamScanner.Models;

namespace SteamScanner.Services;

/// <summary>
/// Turns one app's raw PICS/appinfo KeyValues into the bytes its Windows install would actually take —
/// the same arithmetic the Steam client does before showing "needs X GB" on an app you haven't
/// installed yet. Works identically whether the KeyValues came from live PICS or the local
/// <c>appinfo.vdf</c> cache (<see cref="Vdf.AppInfoCacheReader"/>).
/// </summary>
public static class DepotSizeCalculator
{
    private const string TargetOs = "windows";
    private const string TargetArch = "64";
    private const int MaxDepotProxyDepth = 8;

    public sealed record AppSizeResult(long InstallBytes, SizeSource SizeSource, Dictionary<uint, long> DepotBreakdown)
    {
        public static readonly AppSizeResult Unknown = new(0, SizeSource.Unknown, new());
        public static readonly AppSizeResult Unavailable = new(0, SizeSource.Unavailable, new());
    }

    /// <summary>
    /// Computes an app's install size. <paramref name="resolveAppInfo"/> is used to look up another
    /// app's KeyValues when a depot is a "shared install" proxy (e.g. a redistributables depot that
    /// physically belongs to another app) — pass a function backed by whatever batch of PICS results
    /// is already in hand; it may return null if that app wasn't fetched, in which case that one depot
    /// is simply left out rather than failing the whole app.
    /// </summary>
    /// <remarks>
    /// Known gap: when a game keeps some depots inside a DLC's own appinfo entry rather than its own
    /// ("hasdepotsindlc"), those depots aren't picked up here unless that DLC's KeyValues were merged
    /// into <paramref name="appInfo"/> beforehand. This affects a minority of games; most list DLC
    /// depots directly under the base game with a "dlcappid" field, which <em>is</em> handled below.
    /// </remarks>
    public static AppSizeResult Calculate(
        uint appId,
        KeyValue? appInfo,
        IReadOnlySet<uint> ownedAppIds,
        Func<uint, KeyValue?> resolveAppInfo,
        bool includeOptionalDepots = false)
    {
        if (appInfo == null || appInfo == KeyValue.Invalid)
        {
            return AppSizeResult.Unknown;
        }

        var depots = appInfo["depots"];
        if (depots == KeyValue.Invalid || depots.Children.Count == 0)
        {
            return AppSizeResult.Unavailable;
        }

        var candidates = depots.Children
            .Where(d => uint.TryParse(d.Name, out _))
            .Where(d => IsWindowsCompatible(d))
            .Where(d => includeOptionalDepots || !d["optional"].AsBoolean())
            .Where(d => IsOwnedOrNotDlc(d, ownedAppIds))
            .ToList();

        // A depot only present in a 32-bit variant should still count when there's no 64-bit sibling.
        var has64BitVariant = candidates.Any(d => string.Equals(d["config"]["osarch"].AsString(), TargetArch, StringComparison.OrdinalIgnoreCase));
        if (has64BitVariant)
        {
            candidates = candidates.Where(d => !string.Equals(d["config"]["osarch"].AsString(), "32", StringComparison.OrdinalIgnoreCase)).ToList();
        }

        var breakdown = new Dictionary<uint, long>();
        foreach (var depotNode in candidates)
        {
            var depotId = uint.Parse(depotNode.Name!);
            var size = ResolveDepotSize(depotId, depotNode, appId, resolveAppInfo, depth: 0);
            if (size > 0)
            {
                breakdown[depotId] = size;
            }
        }

        return breakdown.Count == 0
            ? AppSizeResult.Unavailable
            : new AppSizeResult(breakdown.Values.Sum(), SizeSource.Pics, breakdown);
    }

    private static bool IsWindowsCompatible(KeyValue depotNode)
    {
        var osList = depotNode["config"]["oslist"].AsString();
        return string.IsNullOrWhiteSpace(osList)
               || osList.Split(',').Any(os => string.Equals(os.Trim(), TargetOs, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsOwnedOrNotDlc(KeyValue depotNode, IReadOnlySet<uint> ownedAppIds)
    {
        var dlcAppId = depotNode["dlcappid"].AsUnsignedInteger();
        return dlcAppId == 0 || ownedAppIds.Contains(dlcAppId);
    }

    /// <summary>
    /// A depot's manifest size, following "depotfromapp" proxies (shared installs) into another app's
    /// KeyValues when this app's own entry has no manifest of its own.
    /// </summary>
    private static long ResolveDepotSize(uint depotId, KeyValue depotNode, uint owningAppId, Func<uint, KeyValue?> resolveAppInfo, int depth)
    {
        var manifestSize = depotNode["manifests"]["public"]["size"].AsLong();
        if (manifestSize > 0)
        {
            return manifestSize;
        }

        // Pre-2014-era depots sometimes only ever had this flat field.
        var legacyMaxSize = depotNode["maxsize"].AsLong();
        if (legacyMaxSize > 0)
        {
            return legacyMaxSize;
        }

        if (depth >= MaxDepotProxyDepth)
        {
            return 0;
        }

        var proxyAppId = depotNode["depotfromapp"].AsUnsignedInteger();
        if (proxyAppId == 0 || proxyAppId == owningAppId)
        {
            return 0;
        }

        var otherAppInfo = resolveAppInfo(proxyAppId);
        var otherDepotNode = otherAppInfo?["depots"][depotId.ToString()];
        if (otherDepotNode == null || otherDepotNode == KeyValue.Invalid)
        {
            return 0;
        }

        return ResolveDepotSize(depotId, otherDepotNode, proxyAppId, resolveAppInfo, depth + 1);
    }
}
