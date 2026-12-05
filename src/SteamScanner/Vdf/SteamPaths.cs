using System.IO;
using Microsoft.Win32;

namespace SteamScanner.Vdf;

/// <summary>
/// Locates the local Steam installation.
/// </summary>
public static class SteamPaths
{
    private static readonly string[] DefaultCandidates =
    [
        @"C:\Program Files (x86)\Steam",
        @"C:\Program Files\Steam",
    ];

    /// <summary>
    /// Finds the Steam install directory via the registry, falling back to well-known default paths.
    /// Returns null when Steam cannot be located at all.
    /// </summary>
    public static string? FindInstallPath()
    {
        var fromRegistry = ReadRegistryPath(Registry.CurrentUser, @"Software\Valve\Steam", "SteamPath")
            ?? ReadRegistryPath(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath")
            ?? ReadRegistryPath(Registry.LocalMachine, @"SOFTWARE\Valve\Steam", "InstallPath");

        if (fromRegistry != null && Directory.Exists(fromRegistry))
        {
            return fromRegistry;
        }

        return DefaultCandidates.FirstOrDefault(Directory.Exists);
    }

    private static string? ReadRegistryPath(RegistryKey root, string subKeyPath, string valueName)
    {
        try
        {
            using var key = root.OpenSubKey(subKeyPath);
            var raw = key?.GetValue(valueName) as string;
            if (string.IsNullOrWhiteSpace(raw))
            {
                return null;
            }

            // The registry stores this with forward slashes and lowercase drive letters on some installs.
            return Path.GetFullPath(raw.Replace('/', '\\'));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
        {
            return null;
        }
    }

    public static string LibraryFoldersVdf(string steamInstallPath) =>
        Path.Combine(steamInstallPath, "steamapps", "libraryfolders.vdf");

    public static string LoginUsersVdf(string steamInstallPath) =>
        Path.Combine(steamInstallPath, "config", "loginusers.vdf");

    public static string AppInfoCache(string steamInstallPath) =>
        Path.Combine(steamInstallPath, "appcache", "appinfo.vdf");

    public static string UserDataRoot(string steamInstallPath) =>
        Path.Combine(steamInstallPath, "userdata");
}
