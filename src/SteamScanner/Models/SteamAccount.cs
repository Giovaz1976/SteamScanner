namespace SteamScanner.Models;

/// <summary>
/// A Steam account found in the local client's <c>config\loginusers.vdf</c>.
/// </summary>
public sealed class SteamAccount
{
    private const ulong AccountIdBase = 76561197960265728UL;

    public required ulong SteamId64 { get; init; }
    public required string AccountName { get; init; }
    public string PersonaName { get; init; } = string.Empty;

    /// <summary>The 32-bit id used for <c>userdata\&lt;id&gt;\</c> folder names.</summary>
    public uint AccountId => (uint)(SteamId64 - AccountIdBase);

    public override string ToString() =>
        string.IsNullOrEmpty(PersonaName) ? AccountName : $"{PersonaName} ({AccountName})";
}
