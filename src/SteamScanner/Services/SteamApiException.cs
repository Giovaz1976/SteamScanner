namespace SteamScanner.Services;

/// <summary>
/// A Steam-side failure (Web API or PICS) with a message meant to be shown directly to the user —
/// what went wrong and, where possible, what to do about it.
/// </summary>
public sealed class SteamApiException : Exception
{
    public SteamApiException(string message) : base(message)
    {
    }

    public SteamApiException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
