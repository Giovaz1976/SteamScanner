namespace SteamScanner.Models;

/// <summary>
/// One Steam library folder as declared in <c>steamapps\libraryfolders.vdf</c>.
/// </summary>
public sealed class SteamLibrary
{
    public required string Path { get; init; }

    /// <summary>False when the underlying drive isn't currently mounted (e.g. an unplugged external drive).</summary>
    public bool IsAvailable { get; init; } = true;
}
