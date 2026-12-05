namespace SteamScanner.Models;

/// <summary>
/// A game found locally installed via its <c>appmanifest_*.acf</c>.
/// </summary>
public sealed class InstalledGame
{
    public required uint AppId { get; init; }
    public required string Name { get; init; }
    public required string InstallDir { get; init; }
    public required string LibraryPath { get; init; }

    /// <summary>Exact installed size as last reported by Steam itself.</summary>
    public required long SizeOnDisk { get; init; }

    public IReadOnlyList<uint> InstalledDepotIds { get; init; } = Array.Empty<uint>();

    /// <summary>Full path to this game's install folder.</summary>
    public string FullPath => System.IO.Path.Combine(LibraryPath, "steamapps", "common", InstallDir);
}
