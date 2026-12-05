using System.IO;
using SteamKit2;
using SteamScanner.Models;

namespace SteamScanner.Vdf;

/// <summary>
/// Reads what Steam has installed locally: library folders and each one's <c>appmanifest_*.acf</c> files.
/// </summary>
public static class LocalLibraryScanner
{
    /// <summary>
    /// Parses <c>steamapps\libraryfolders.vdf</c> into the library folders it declares.
    /// Always includes the main Steam install folder itself, even if the file is missing.
    /// </summary>
    public static List<SteamLibrary> GetLibraries(string steamInstallPath)
    {
        var libraries = new List<SteamLibrary>
        {
            new() { Path = steamInstallPath, IsAvailable = Directory.Exists(steamInstallPath) }
        };

        var vdfPath = SteamPaths.LibraryFoldersVdf(steamInstallPath);
        var root = KeyValue.LoadAsText(vdfPath);
        if (root == null)
        {
            return libraries;
        }

        foreach (var entry in root.Children)
        {
            var path = entry["path"].AsString();
            if (string.IsNullOrWhiteSpace(path))
            {
                continue;
            }

            var normalized = Path.GetFullPath(path);
            if (libraries.Any(l => string.Equals(l.Path, normalized, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            libraries.Add(new SteamLibrary { Path = normalized, IsAvailable = Directory.Exists(normalized) });
        }

        return libraries;
    }

    /// <summary>
    /// Reads every <c>appmanifest_*.acf</c> in the given libraries. Libraries that aren't currently
    /// mounted (an unplugged external drive, say) are skipped rather than failing the whole scan.
    /// </summary>
    public static Dictionary<uint, InstalledGame> GetInstalledGames(IEnumerable<SteamLibrary> libraries)
    {
        var result = new Dictionary<uint, InstalledGame>();

        foreach (var library in libraries)
        {
            if (!library.IsAvailable)
            {
                continue;
            }

            var steamappsDir = Path.Combine(library.Path, "steamapps");
            if (!Directory.Exists(steamappsDir))
            {
                continue;
            }

            foreach (var manifestPath in Directory.EnumerateFiles(steamappsDir, "appmanifest_*.acf"))
            {
                var game = TryParseManifest(manifestPath, library.Path);
                if (game != null)
                {
                    result[game.AppId] = game;
                }
            }
        }

        return result;
    }

    private static InstalledGame? TryParseManifest(string manifestPath, string libraryPath)
    {
        KeyValue? root;
        try
        {
            root = KeyValue.LoadAsText(manifestPath);
        }
        catch (IOException)
        {
            // Steam can be writing to this file right as we read it; skip it this scan rather than crash.
            return null;
        }

        if (root == null)
        {
            return null;
        }

        var appId = root["appid"].AsUnsignedInteger();
        var installDir = root["installdir"].AsString();
        if (appId == 0 || string.IsNullOrWhiteSpace(installDir))
        {
            return null;
        }

        var depotIds = root["InstalledDepots"].Children
            .Select(d => uint.TryParse(d.Name, out var id) ? id : 0)
            .Where(id => id != 0)
            .ToList();

        return new InstalledGame
        {
            AppId = appId,
            Name = root["name"].AsString() ?? $"appid_{appId}",
            InstallDir = installDir,
            LibraryPath = libraryPath,
            SizeOnDisk = root["SizeOnDisk"].AsLong(),
            InstalledDepotIds = depotIds,
        };
    }
}
