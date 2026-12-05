using System.IO;
using System.Text;
using System.Text.Json;
using SteamScanner.Models;

namespace SteamScanner.Services;

/// <summary>Writes the scanned inventory out to CSV or JSON for use outside the app (Excel, scripts, etc.).</summary>
public static class InventoryExporter
{
    public static void ExportCsv(IEnumerable<GameEntry> games, string path)
    {
        var sb = new StringBuilder();
        sb.AppendLine("appid,name,installed,owned,library,install_bytes,download_bytes,saves_bytes,size_source");

        foreach (var g in games.OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase))
        {
            sb.Append(g.AppId).Append(',');
            sb.Append(CsvEscape(g.Name)).Append(',');
            sb.Append(g.IsInstalled).Append(',');
            sb.Append(g.IsOwned?.ToString() ?? "desconocido").Append(',');
            sb.Append(CsvEscape(g.LibraryPath ?? string.Empty)).Append(',');
            sb.Append(g.InstallBytes).Append(',');
            sb.Append(g.DownloadBytes).Append(',');
            sb.Append(g.SavesBytes).Append(',');
            sb.Append(g.SizeSource).Append('\n');
        }

        File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
    }

    private static string CsvEscape(string value)
    {
        if (value.IndexOfAny([',', '"', '\n', '\r']) < 0)
        {
            return value;
        }

        return $"\"{value.Replace("\"", "\"\"")}\"";
    }

    public static void ExportJson(IEnumerable<GameEntry> games, string path)
    {
        var rows = games
            .OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => new
            {
                appid = g.AppId,
                name = g.Name,
                installed = g.IsInstalled,
                owned = g.IsOwned,
                library = g.LibraryPath,
                install_bytes = g.InstallBytes,
                download_bytes = g.DownloadBytes,
                saves_bytes = g.SavesBytes,
                size_source = g.SizeSource.ToString(),
            });

        var json = JsonSerializer.Serialize(rows, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(path, json, Encoding.UTF8);
    }
}
