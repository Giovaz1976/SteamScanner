namespace SteamScanner.Models;

/// <summary>
/// The computed result of "how much space do the selected games need, and does it fit".
/// </summary>
public sealed class BackupEstimate
{
    public required long RequiredBytes { get; init; }
    public required long RequiredCompressedBytes { get; init; }
    public required int SelectedCount { get; init; }
    public required int UnknownCount { get; init; }

    public string? TargetPath { get; init; }
    public long? TargetFreeBytes { get; init; }

    public bool? Fits => TargetFreeBytes.HasValue ? TargetFreeBytes.Value >= RequiredBytes : null;

    public long? ShortfallBytes =>
        Fits == false ? RequiredBytes - TargetFreeBytes!.Value : null;
}
