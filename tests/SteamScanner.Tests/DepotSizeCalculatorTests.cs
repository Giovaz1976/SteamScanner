using SteamKit2;
using SteamScanner.Models;
using SteamScanner.Services;

namespace SteamScanner.Tests;

public class DepotSizeCalculatorTests
{
    private static readonly IReadOnlySet<uint> NoOwnedDlc = new HashSet<uint>();

    private static KeyValue Node(string name, params KeyValue[] children)
    {
        var kv = new KeyValue(name);
        foreach (var child in children)
        {
            kv.Children.Add(child);
        }
        return kv;
    }

    private static KeyValue Leaf(string name, string value) => new(name, value);

    private static KeyValue AppInfoWithDepots(params KeyValue[] depots) => Node("appinfo", Node("depots", depots));

    private static KeyValue WindowsDepot(string id, long size, string oslist = "windows", bool optional = false, uint dlcAppId = 0)
    {
        var depot = Node(id,
            Node("config", Leaf("oslist", oslist)),
            Node("manifests", Node("public", Leaf("size", size.ToString()))));

        if (optional)
        {
            depot.Children.Add(Leaf("optional", "1"));
        }

        if (dlcAppId != 0)
        {
            depot.Children.Add(Leaf("dlcappid", dlcAppId.ToString()));
        }

        return depot;
    }

    [Fact]
    public void Calculate_NullAppInfo_ReturnsUnknown()
    {
        var result = DepotSizeCalculator.Calculate(1, appInfo: null, NoOwnedDlc, _ => null);

        Assert.Equal(SizeSource.Unknown, result.SizeSource);
        Assert.Equal(0, result.InstallBytes);
    }

    [Fact]
    public void Calculate_NoDepotsSection_ReturnsUnavailable()
    {
        var appInfo = Node("appinfo", Node("common", Leaf("name", "No Depots App")));

        var result = DepotSizeCalculator.Calculate(1, appInfo, NoOwnedDlc, _ => null);

        Assert.Equal(SizeSource.Unavailable, result.SizeSource);
    }

    [Fact]
    public void Calculate_SumsWindowsDepotSizes()
    {
        var appInfo = AppInfoWithDepots(
            WindowsDepot("10", 1000),
            WindowsDepot("11", 2000));

        var result = DepotSizeCalculator.Calculate(1, appInfo, NoOwnedDlc, _ => null);

        Assert.Equal(SizeSource.Pics, result.SizeSource);
        Assert.Equal(3000, result.InstallBytes);
        Assert.Equal(1000, result.DepotBreakdown[10]);
        Assert.Equal(2000, result.DepotBreakdown[11]);
    }

    [Fact]
    public void Calculate_ExcludesMacOnlyDepot()
    {
        var appInfo = AppInfoWithDepots(
            WindowsDepot("10", 1000, oslist: "windows"),
            WindowsDepot("20", 5000, oslist: "macos"));

        var result = DepotSizeCalculator.Calculate(1, appInfo, NoOwnedDlc, _ => null);

        Assert.Equal(1000, result.InstallBytes);
        Assert.False(result.DepotBreakdown.ContainsKey(20));
    }

    [Fact]
    public void Calculate_DepotWithNoOsListIsAssumedCompatible()
    {
        var depot = Node("10",
            Node("manifests", Node("public", Leaf("size", "1234"))));

        var result = DepotSizeCalculator.Calculate(1, AppInfoWithDepots(depot), NoOwnedDlc, _ => null);

        Assert.Equal(1234, result.InstallBytes);
    }

    [Fact]
    public void Calculate_OptionalDepotExcludedByDefault_IncludedWhenRequested()
    {
        var appInfo = AppInfoWithDepots(WindowsDepot("10", 999, optional: true));

        var excluded = DepotSizeCalculator.Calculate(1, appInfo, NoOwnedDlc, _ => null, includeOptionalDepots: false);
        var included = DepotSizeCalculator.Calculate(1, appInfo, NoOwnedDlc, _ => null, includeOptionalDepots: true);

        Assert.Equal(SizeSource.Unavailable, excluded.SizeSource);
        Assert.Equal(999, included.InstallBytes);
    }

    [Fact]
    public void Calculate_UnownedDlcDepotExcluded_OwnedDlcDepotIncluded()
    {
        var appInfo = AppInfoWithDepots(WindowsDepot("10", 500, dlcAppId: 777));

        var notOwned = DepotSizeCalculator.Calculate(1, appInfo, NoOwnedDlc, _ => null);
        var owned = DepotSizeCalculator.Calculate(1, appInfo, new HashSet<uint> { 777 }, _ => null);

        Assert.Equal(SizeSource.Unavailable, notOwned.SizeSource);
        Assert.Equal(500, owned.InstallBytes);
    }

    [Fact]
    public void Calculate_LegacyMaxSizeFieldIsUsedWhenNoManifestSize()
    {
        var depot = Node("10", Leaf("maxsize", "4242"));

        var result = DepotSizeCalculator.Calculate(1, AppInfoWithDepots(depot), NoOwnedDlc, _ => null);

        Assert.Equal(4242, result.InstallBytes);
    }

    [Fact]
    public void Calculate_SharedInstallDepot_ResolvesSizeFromProxyApp()
    {
        // App 1's depot 10 has no manifest of its own; it's a shared-install proxy to app 2's depot 10.
        var ownApp = AppInfoWithDepots(Node("10", Leaf("depotfromapp", "2")));
        var proxyApp = AppInfoWithDepots(Node("10", Node("manifests", Node("public", Leaf("size", "6000")))));

        var result = DepotSizeCalculator.Calculate(1, ownApp, NoOwnedDlc, appId => appId == 2 ? proxyApp : null);

        Assert.Equal(6000, result.InstallBytes);
        Assert.Equal(6000, result.DepotBreakdown[10]);
    }

    [Fact]
    public void Calculate_SharedInstallDepot_MissingProxyAppYieldsZeroForThatDepotOnly()
    {
        var ownApp = AppInfoWithDepots(
            Node("10", Leaf("depotfromapp", "2")),
            WindowsDepot("11", 100));

        var result = DepotSizeCalculator.Calculate(1, ownApp, NoOwnedDlc, _ => null);

        Assert.Equal(100, result.InstallBytes);
        Assert.False(result.DepotBreakdown.ContainsKey(10));
    }

    [Fact]
    public void Calculate_Prefers64BitDepotOverSibling32BitDepot()
    {
        var depot64 = Node("1064", Node("config", Leaf("osarch", "64")), Node("manifests", Node("public", Leaf("size", "100"))));
        var depot32 = Node("1032", Node("config", Leaf("osarch", "32")), Node("manifests", Node("public", Leaf("size", "999"))));

        var result = DepotSizeCalculator.Calculate(1, AppInfoWithDepots(depot64, depot32), NoOwnedDlc, _ => null);

        Assert.Equal(100, result.InstallBytes);
    }

    [Fact]
    public void Calculate_32BitOnlyDepotIsStillCountedWhenNo64BitSiblingExists()
    {
        var depot32 = Node("1032", Node("config", Leaf("osarch", "32")), Node("manifests", Node("public", Leaf("size", "999"))));

        var result = DepotSizeCalculator.Calculate(1, AppInfoWithDepots(depot32), NoOwnedDlc, _ => null);

        Assert.Equal(999, result.InstallBytes);
    }
}
