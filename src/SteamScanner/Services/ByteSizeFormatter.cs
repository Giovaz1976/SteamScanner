namespace SteamScanner.Services;

/// <summary>
/// Formats byte counts in binary (1024-based) units labeled "GB"/"MB", matching what Windows Explorer
/// and the Steam client themselves show — so the figures in this app line up with what the user sees
/// when picking a destination drive.
/// </summary>
public static class ByteSizeFormatter
{
    private const double Ki = 1024d;
    private const double Mi = Ki * 1024d;
    private const double Gi = Mi * 1024d;
    private const double Ti = Gi * 1024d;

    public static string Format(long bytes)
    {
        if (bytes <= 0)
        {
            return "0 GB";
        }

        return bytes switch
        {
            _ when bytes >= Ti => $"{bytes / Ti:0.##} TB",
            _ when bytes >= Gi => $"{bytes / Gi:0.##} GB",
            _ when bytes >= Mi => $"{bytes / Mi:0.#} MB",
            _ when bytes >= Ki => $"{bytes / Ki:0.#} KB",
            _ => $"{bytes} B",
        };
    }
}
