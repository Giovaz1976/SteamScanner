using System.IO;
using SteamScanner.Models;

namespace SteamScanner.Services;

/// <summary>
/// Totals up what backing up a set of selected games actually costs, deduping any depot two of them
/// physically share on disk, and compares that against a destination's free space.
/// </summary>
public static class BackupEstimateCalculator
{
    public static BackupEstimate Calculate(IReadOnlyCollection<GameEntry> selected, string? targetPath)
    {
        var sharedDepotBytes = new Dictionary<uint, long>();
        long total = 0;
        var unknownCount = 0;

        foreach (var game in selected)
        {
            if (game.SizeSource is SizeSource.Unknown or SizeSource.Unavailable)
            {
                unknownCount++;
                continue;
            }

            total += game.SavesBytes;

            if (game.DepotBreakdown is { Count: > 0 } breakdown)
            {
                // Estimated (not-installed) entry: depot bytes are deduped globally below, since two
                // selected games can point at the very same on-disk depot (e.g. a shared redistributable).
                foreach (var (depotId, bytes) in breakdown)
                {
                    sharedDepotBytes[depotId] = bytes;
                }
            }
            else
            {
                // Installed entry: SizeOnDisk is already that one game's own, non-overlapping folder size.
                total += game.InstallBytes;
            }
        }

        total += sharedDepotBytes.Values.Sum();

        var freeBytes = TryGetFreeBytes(targetPath);

        return new BackupEstimate
        {
            RequiredBytes = total,
            // PICS/appinfo exposes install size, not a separate compressed download size (see
            // DepotSizeCalculator) — this mirrors RequiredBytes rather than inventing a compression ratio.
            RequiredCompressedBytes = total,
            SelectedCount = selected.Count,
            UnknownCount = unknownCount,
            TargetPath = targetPath,
            TargetFreeBytes = freeBytes,
        };
    }

    private static long? TryGetFreeBytes(string? targetPath)
    {
        if (string.IsNullOrWhiteSpace(targetPath))
        {
            return null;
        }

        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(targetPath));
            return string.IsNullOrEmpty(root) ? null : new DriveInfo(root).AvailableFreeSpace;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
        {
            return null;
        }
    }
}
