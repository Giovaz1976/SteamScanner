using System.IO;

namespace SteamScanner.Vdf;

/// <summary>
/// Sums local save/config data under <c>userdata\&lt;accountId&gt;\&lt;appid&gt;\</c> for a Steam account.
/// </summary>
public static class UserDataScanner
{
    /// <summary>
    /// Bytes of save/config data per app id for one account. Non-numeric folders (Steam's own
    /// "config") are skipped; a folder that happens to be a low, unused app id is harmless noise
    /// since it simply won't match any game in the inventory.
    /// </summary>
    public static Dictionary<uint, long> GetSavesBytesByApp(string steamInstallPath, uint accountId)
    {
        var result = new Dictionary<uint, long>();

        var accountDir = Path.Combine(SteamPaths.UserDataRoot(steamInstallPath), accountId.ToString());
        if (!Directory.Exists(accountDir))
        {
            return result;
        }

        foreach (var appDir in Directory.EnumerateDirectories(accountDir))
        {
            if (!uint.TryParse(Path.GetFileName(appDir), out var appId))
            {
                continue;
            }

            result[appId] = GetDirectorySize(appDir);
        }

        return result;
    }

    private static long GetDirectorySize(string path)
    {
        long total = 0;

        IEnumerable<string> files;
        try
        {
            files = Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return 0;
        }

        foreach (var file in files)
        {
            try
            {
                total += new FileInfo(file).Length;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A file that vanished or is locked mid-scan; skip it rather than fail the whole total.
            }
        }

        return total;
    }
}
