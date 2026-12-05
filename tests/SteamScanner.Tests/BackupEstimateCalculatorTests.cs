using SteamScanner.Models;
using SteamScanner.Services;

namespace SteamScanner.Tests;

public class BackupEstimateCalculatorTests
{
    private static GameEntry Installed(uint appId, long sizeOnDisk, long saves = 0) => new()
    {
        AppId = appId,
        Name = $"Installed {appId}",
        IsInstalled = true,
        IsOwned = true,
        InstallBytes = sizeOnDisk,
        DownloadBytes = sizeOnDisk,
        SavesBytes = saves,
        SizeSource = SizeSource.Manifest,
    };

    private static GameEntry Estimated(uint appId, Dictionary<uint, long> depotBreakdown, long saves = 0) => new()
    {
        AppId = appId,
        Name = $"Estimated {appId}",
        IsInstalled = false,
        IsOwned = true,
        InstallBytes = depotBreakdown.Values.Sum(),
        DownloadBytes = depotBreakdown.Values.Sum(),
        SavesBytes = saves,
        SizeSource = SizeSource.Pics,
        DepotBreakdown = depotBreakdown,
    };

    private static GameEntry Unknown(uint appId) => new()
    {
        AppId = appId,
        Name = $"Unknown {appId}",
        IsOwned = true,
        SizeSource = SizeSource.Unknown,
    };

    [Fact]
    public void Calculate_SumsInstalledAndEstimatedGames()
    {
        var selected = new[]
        {
            Installed(1, sizeOnDisk: 1000),
            Estimated(2, new Dictionary<uint, long> { [100] = 2000 }),
        };

        var estimate = BackupEstimateCalculator.Calculate(selected, targetPath: null);

        Assert.Equal(3000, estimate.RequiredBytes);
        Assert.Equal(0, estimate.UnknownCount);
    }

    [Fact]
    public void Calculate_DedupesASharedDepotAcrossTwoEstimatedGames()
    {
        // Both games reference the same physical redistributables depot (id 999).
        var selected = new[]
        {
            Estimated(1, new Dictionary<uint, long> { [10] = 1000, [999] = 500 }),
            Estimated(2, new Dictionary<uint, long> { [20] = 2000, [999] = 500 }),
        };

        var estimate = BackupEstimateCalculator.Calculate(selected, targetPath: null);

        // 1000 + 2000 + 500 (shared depot counted once, not twice)
        Assert.Equal(3500, estimate.RequiredBytes);
    }

    [Fact]
    public void Calculate_InstalledGamesAreNeverDeduped_EachManifestSizeIsAlreadyDisjoint()
    {
        var selected = new[]
        {
            Installed(1, sizeOnDisk: 1000),
            Installed(2, sizeOnDisk: 2000),
        };

        var estimate = BackupEstimateCalculator.Calculate(selected, targetPath: null);

        Assert.Equal(3000, estimate.RequiredBytes);
    }

    [Fact]
    public void Calculate_UnknownOrUnavailableGamesAreExcludedFromTotalButCounted()
    {
        var selected = new[]
        {
            Installed(1, sizeOnDisk: 1000),
            Unknown(2),
        };

        var estimate = BackupEstimateCalculator.Calculate(selected, targetPath: null);

        Assert.Equal(1000, estimate.RequiredBytes);
        Assert.Equal(1, estimate.UnknownCount);
        Assert.Equal(2, estimate.SelectedCount);
    }

    [Fact]
    public void Calculate_SavesBytesAreAddedPerGame_NeverDeduped()
    {
        var selected = new[]
        {
            Estimated(1, new Dictionary<uint, long> { [10] = 1000 }, saves: 50),
            Estimated(2, new Dictionary<uint, long> { [20] = 2000 }, saves: 75),
        };

        var estimate = BackupEstimateCalculator.Calculate(selected, targetPath: null);

        Assert.Equal(1000 + 2000 + 50 + 75, estimate.RequiredBytes);
    }

    [Fact]
    public void Calculate_NoTargetPath_LeavesFreeBytesAndFitsNull()
    {
        var estimate = BackupEstimateCalculator.Calculate([Installed(1, 1000)], targetPath: null);

        Assert.Null(estimate.TargetFreeBytes);
        Assert.Null(estimate.Fits);
    }

    [Fact]
    public void Calculate_TargetThatObviouslyFits_ReportsFitsTrueAndNoShortfall()
    {
        // Requires 1 byte against whatever free space the temp drive actually has — always fits.
        var tempRoot = Path.GetTempPath();
        var estimate = BackupEstimateCalculator.Calculate([Installed(1, sizeOnDisk: 1)], tempRoot);

        Assert.NotNull(estimate.TargetFreeBytes);
        Assert.True(estimate.Fits);
        Assert.Null(estimate.ShortfallBytes);
    }

    [Fact]
    public void Calculate_TargetThatCannotPossiblyFit_ReportsFitsFalseWithShortfall()
    {
        var tempRoot = Path.GetTempPath();
        var hugeSize = long.MaxValue / 2;

        var estimate = BackupEstimateCalculator.Calculate([Installed(1, sizeOnDisk: hugeSize)], tempRoot);

        Assert.False(estimate.Fits);
        Assert.True(estimate.ShortfallBytes > 0);
    }

    [Fact]
    public void Calculate_InvalidTargetPath_LeavesFreeBytesNullRatherThanThrowing()
    {
        var estimate = BackupEstimateCalculator.Calculate([Installed(1, 1000)], targetPath: "::not a real path::");

        Assert.Null(estimate.TargetFreeBytes);
    }
}
