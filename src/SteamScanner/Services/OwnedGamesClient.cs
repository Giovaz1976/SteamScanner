using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SteamScanner.Services;

/// <summary>One game from <c>IPlayerService/GetOwnedGames</c> — the account's full library, not just what's installed.</summary>
public sealed class OwnedGame
{
    public required uint AppId { get; init; }
    public required string Name { get; init; }
    public int PlaytimeMinutes { get; init; }
}

/// <summary>
/// Calls the Steam Web API to list every game an account owns. This only gives names and app ids —
/// no size information lives here; that comes from PICS (<see cref="PicsSizeProvider"/>).
/// </summary>
public sealed class OwnedGamesClient
{
    private readonly HttpClient _http;

    public OwnedGamesClient(HttpClient? httpClient = null)
    {
        _http = httpClient ?? new HttpClient();
    }

    public async Task<List<OwnedGame>> GetOwnedGamesAsync(string apiKey, ulong steamId64, CancellationToken ct = default)
    {
        var url = "https://api.steampowered.com/IPlayerService/GetOwnedGames/v1/" +
                   $"?key={Uri.EscapeDataString(apiKey)}&steamid={steamId64}" +
                   "&include_appinfo=1&include_played_free_games=1&format=json";

        HttpResponseMessage response;
        try
        {
            response = await _http.GetAsync(url, ct);
        }
        catch (HttpRequestException ex)
        {
            throw new SteamApiException($"No se pudo contactar la Steam Web API: {ex.Message}", ex);
        }

        if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
        {
            throw new SteamApiException(
                "API Key inválida o revocada. Genera una nueva en https://steamcommunity.com/dev/apikey");
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new SteamApiException($"Steam respondió con un error inesperado (HTTP {(int)response.StatusCode}).");
        }

        GetOwnedGamesEnvelope? envelope;
        try
        {
            using var stream = await response.Content.ReadAsStreamAsync(ct);
            envelope = await JsonSerializer.DeserializeAsync<GetOwnedGamesEnvelope>(stream, cancellationToken: ct);
        }
        catch (JsonException ex)
        {
            throw new SteamApiException($"Respuesta de Steam no reconocida: {ex.Message}", ex);
        }

        var games = envelope?.Response?.Games;
        if (games == null || games.Count == 0)
        {
            throw new SteamApiException(
                "No se encontraron juegos para esta cuenta. Revisa que el perfil tenga \"Detalles del juego\" " +
                "en Público (perfil de Steam → Editar perfil → Privacidad) y que el SteamID64 sea correcto.");
        }

        return games
            .Select(g => new OwnedGame
            {
                AppId = g.AppId,
                Name = string.IsNullOrWhiteSpace(g.Name) ? $"appid_{g.AppId}" : g.Name,
                PlaytimeMinutes = g.PlaytimeForeverMinutes,
            })
            .ToList();
    }

    private sealed class GetOwnedGamesEnvelope
    {
        [JsonPropertyName("response")]
        public GetOwnedGamesResponse? Response { get; set; }
    }

    private sealed class GetOwnedGamesResponse
    {
        [JsonPropertyName("game_count")]
        public int GameCount { get; set; }

        [JsonPropertyName("games")]
        public List<GetOwnedGamesGame>? Games { get; set; }
    }

    private sealed class GetOwnedGamesGame
    {
        [JsonPropertyName("appid")]
        public uint AppId { get; set; }

        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("playtime_forever")]
        public int PlaytimeForeverMinutes { get; set; }
    }
}
