using System.IO;
using System.Text.Json;
using SteamScanner.Models;

namespace SteamScanner.Services;

/// <summary>One cached app size, keyed by app id in <see cref="PicsCache"/>.</summary>
public sealed class PicsCacheEntry
{
    /// <summary>PICS change number this was computed from, or 0 for a size read from the offline appinfo.vdf fallback.</summary>
    public uint ChangeNumber { get; set; }
    public long InstallBytes { get; set; }
    public SizeSource SizeSource { get; set; }
    public Dictionary<uint, long> DepotBreakdown { get; set; } = new();
}

/// <summary>
/// Local, durable copy of computed app sizes at <c>%LOCALAPPDATA%\SteamScanner\pics-cache.json</c>.
/// Its job is resilience, not avoiding the PICS round trip: a scan with a live connection still asks
/// PICS directly (one batched request covers hundreds of apps, so that's already fast). This cache is
/// what lets a scan still show estimated sizes when PICS or the network isn't reachable at all.
/// </summary>
public sealed class PicsCache
{
    private readonly string _path;
    private readonly Dictionary<uint, PicsCacheEntry> _entries;

    public PicsCache(string? path = null)
    {
        _path = path ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SteamScanner", "pics-cache.json");
        _entries = Load(_path);
    }

    private static Dictionary<uint, PicsCacheEntry> Load(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return new();
            }

            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<Dictionary<uint, PicsCacheEntry>>(json) ?? new();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var json = JsonSerializer.Serialize(_entries, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(_path, json);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A lost cache only costs the next scan its offline fallback; never worth failing the scan over.
        }
    }

    public PicsCacheEntry? TryGet(uint appId) => _entries.GetValueOrDefault(appId);

    public void Set(uint appId, uint changeNumber, DepotSizeCalculator.AppSizeResult result)
    {
        _entries[appId] = new PicsCacheEntry
        {
            ChangeNumber = changeNumber,
            InstallBytes = result.InstallBytes,
            SizeSource = result.SizeSource,
            DepotBreakdown = result.DepotBreakdown,
        };
    }
}
