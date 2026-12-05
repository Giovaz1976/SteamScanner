using System.IO;
using System.Text.Json;
using SteamScanner.Models;

namespace SteamScanner.Services;

/// <summary>
/// Everything remembered between runs: the last account used, the last backup destination, and the
/// chosen color theme. The API key is deliberately NOT part of this — it lives only in memory for
/// the current session and is never written to disk, so closing the app forgets it.
/// </summary>
public sealed class AppSettings
{
    public ulong? LastSteamId64 { get; set; }
    public string? LastTargetPath { get; set; }
    public AppTheme Theme { get; set; } = AppTheme.Light;
}

/// <summary>Persists <see cref="AppSettings"/> to <c>%LOCALAPPDATA%\SteamScanner\settings.json</c>.</summary>
public static class SettingsStore
{
    private static readonly string SettingsDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SteamScanner");

    private static readonly string SettingsPath = Path.Combine(SettingsDir, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (!File.Exists(SettingsPath))
            {
                return new AppSettings();
            }

            var json = File.ReadAllText(SettingsPath);
            return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new AppSettings();
        }
    }

    public static void Save(AppSettings settings)
    {
        Directory.CreateDirectory(SettingsDir);
        var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(SettingsPath, json);
    }
}
