using SteamKit2;
using SteamScanner.Models;

namespace SteamScanner.Vdf;

/// <summary>
/// Reads the accounts that have logged into this Steam client from <c>config\loginusers.vdf</c>,
/// so the user can pick one instead of typing a SteamID64 by hand.
/// </summary>
public static class LoginUsersReader
{
    public static List<SteamAccount> GetAccounts(string steamInstallPath)
    {
        var accounts = new List<SteamAccount>();

        var root = KeyValue.LoadAsText(SteamPaths.LoginUsersVdf(steamInstallPath));
        if (root == null)
        {
            return accounts;
        }

        foreach (var entry in root.Children)
        {
            if (!ulong.TryParse(entry.Name, out var steamId64) || steamId64 == 0)
            {
                continue;
            }

            var accountName = entry["AccountName"].AsString();
            if (string.IsNullOrWhiteSpace(accountName))
            {
                continue;
            }

            accounts.Add(new SteamAccount
            {
                SteamId64 = steamId64,
                AccountName = accountName,
                PersonaName = entry["PersonaName"].AsString() ?? string.Empty,
            });
        }

        // Most-recently-used account first, matching the order Steam itself shows on the login screen.
        return accounts
            .OrderByDescending(a => GetTimestamp(root, a.SteamId64))
            .ToList();
    }

    private static long GetTimestamp(KeyValue root, ulong steamId64) =>
        root[steamId64.ToString()]["timestamp"].AsLong();
}
