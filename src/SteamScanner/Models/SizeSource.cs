namespace SteamScanner.Models;

/// <summary>
/// Where a <see cref="GameEntry"/>'s size figures came from, and therefore how much to trust them.
/// </summary>
public enum SizeSource
{
    /// <summary>Exact: <c>SizeOnDisk</c> read from a local <c>appmanifest_*.acf</c>.</summary>
    Manifest,

    /// <summary>Estimated: summed from Steam's PICS depot metadata (same figure the Steam client shows before installing).</summary>
    Pics,

    /// <summary>PICS has data for the app, but none of its depots install on Windows.</summary>
    Unavailable,

    /// <summary>No data at all (app missing from PICS, request failed, etc.).</summary>
    Unknown
}
