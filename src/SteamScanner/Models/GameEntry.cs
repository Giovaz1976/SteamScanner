namespace SteamScanner.Models;

/// <summary>
/// One game in the merged inventory: owned-games list + local installation + PICS depot sizes.
/// </summary>
public sealed class GameEntry
{
    public required uint AppId { get; init; }
    public required string Name { get; init; }

    /// <summary>
    /// Null when ownership was never checked (no API key given, so the owned-games list was never
    /// fetched) — distinct from false, which means the owned-games list was fetched and this app
    /// genuinely wasn't in it (Family Sharing, another account's install, etc.).
    /// </summary>
    public bool? IsOwned { get; init; }

    public bool IsInstalled { get; init; }

    /// <summary>True only when ownership was actually checked and came back negative — not merely unchecked.</summary>
    public bool IsInstalledButNotOwned => IsInstalled && IsOwned == false;

    public string? LibraryPath { get; init; }
    public string? InstallDir { get; init; }

    /// <summary>Bytes the backup of this game's install folder would take.</summary>
    public long InstallBytes { get; init; }

    /// <summary>Bytes Steam would need to download (compressed depot size); same figure the client shows pre-install.</summary>
    public long DownloadBytes { get; init; }

    /// <summary>Local save/config data under <c>userdata\&lt;accountId&gt;\&lt;appid&gt;</c>.</summary>
    public long SavesBytes { get; init; }

    public SizeSource SizeSource { get; init; } = SizeSource.Unknown;

    /// <summary>
    /// For <see cref="Models.SizeSource.Pics"/> entries only: depot id → install bytes. Lets the backup
    /// total dedupe depots two selected games physically share on disk (e.g. a redistributables depot)
    /// by summing each depot id once across the whole selection, instead of once per game.
    /// Null for installed games, whose manifest <see cref="InstallBytes"/> is already an exact,
    /// non-overlapping figure for that one game's own folder.
    /// </summary>
    public IReadOnlyDictionary<uint, long>? DepotBreakdown { get; init; }

    /// <summary>Total minutes played, for display only.</summary>
    public int PlaytimeMinutes { get; init; }

    /// <summary>What the backup of this entry actually costs on its own: install footprint + saves.</summary>
    public long TotalBackupBytes => InstallBytes + SavesBytes;
}
