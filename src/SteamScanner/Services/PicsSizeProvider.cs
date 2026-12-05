using SteamKit2;

namespace SteamScanner.Services;

/// <summary>One app's PICS product info: its current change number (for caching) and raw KeyValues (null if Steam doesn't know this app id).</summary>
public sealed class PicsAppResult
{
    public required uint AppId { get; init; }
    public uint ChangeNumber { get; init; }
    public KeyValue? KeyValues { get; init; }
}

/// <summary>
/// Fetches app size metadata from Steam's PICS system over an anonymous SteamKit2 session — the same
/// data source the Steam client itself reads before showing "this needs X GB" on install. No Steam
/// account credentials are ever used.
/// </summary>
public sealed class PicsSizeProvider : IAsyncDisposable
{
    private const int BatchSize = 200;

    private readonly SteamClient _client = new();
    private readonly CallbackManager _manager;
    private readonly SteamUser _steamUser;
    private readonly SteamApps _steamApps;

    private CancellationTokenSource? _pumpCts;
    private Task? _pumpTask;
    private TaskCompletionSource<bool>? _logOnTcs;
    private bool _loggedOn;

    public PicsSizeProvider()
    {
        _manager = new CallbackManager(_client);
        _steamUser = _client.GetHandler<SteamUser>()!;
        _steamApps = _client.GetHandler<SteamApps>()!;

        _manager.Subscribe<SteamClient.ConnectedCallback>(OnConnected);
        _manager.Subscribe<SteamClient.DisconnectedCallback>(OnDisconnected);
        _manager.Subscribe<SteamUser.LoggedOnCallback>(OnLoggedOn);
    }

    /// <summary>
    /// Fetches product info for the given app ids, connecting/logging on anonymously on first use.
    /// Apps Steam has no record of are simply absent from the result (<c>UnknownApps</c> on the wire).
    /// </summary>
    public async Task<Dictionary<uint, PicsAppResult>> GetProductInfoAsync(
        IReadOnlyCollection<uint> appIds,
        IProgress<(int Done, int Total)>? progress = null,
        CancellationToken ct = default)
    {
        await EnsureConnectedAsync(ct);

        var result = new Dictionary<uint, PicsAppResult>();
        var ids = appIds.Distinct().ToArray();
        var done = 0;

        foreach (var batch in ids.Chunk(BatchSize))
        {
            ct.ThrowIfCancellationRequested();

            AsyncJobMultiple<SteamApps.PICSProductInfoCallback>.ResultSet resultSet;
            try
            {
                var tokens = await _steamApps.PICSGetAccessTokens(batch, Array.Empty<uint>());
                var requests = batch.Select(id => new SteamApps.PICSRequest(id, tokens.AppTokens.GetValueOrDefault(id)));
                resultSet = await _steamApps.PICSGetProductInfo(requests, Enumerable.Empty<SteamApps.PICSRequest>());
            }
            catch (AsyncJobFailedException ex)
            {
                throw new SteamApiException($"Steam no pudo responder la consulta PICS: {ex.Message}", ex);
            }
            catch (TaskCanceledException ex) when (ex.CancellationToken != ct)
            {
                // The AsyncJob's own internal timeout (distinct from our caller's cancellation token).
                throw new SteamApiException("Tiempo de espera agotado consultando PICS.", ex);
            }

            foreach (var callback in resultSet.Results ?? Enumerable.Empty<SteamApps.PICSProductInfoCallback>())
            {
                foreach (var (id, info) in callback.Apps)
                {
                    result[id] = new PicsAppResult { AppId = id, ChangeNumber = info.ChangeNumber, KeyValues = info.KeyValues };
                }
            }

            done += batch.Length;
            progress?.Report((Math.Min(done, ids.Length), ids.Length));
        }

        return result;
    }

    private async Task EnsureConnectedAsync(CancellationToken ct)
    {
        if (_loggedOn)
        {
            return;
        }

        _logOnTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pumpCts = new CancellationTokenSource();
        _pumpTask = Task.Run(() => PumpCallbacks(_pumpCts.Token), CancellationToken.None);

        _client.Connect();

        using var registration = ct.Register(() => _logOnTcs?.TrySetCanceled());
        try
        {
            _loggedOn = await _logOnTcs.Task;
        }
        catch (TaskCanceledException)
        {
            throw new OperationCanceledException(ct);
        }
    }

    private void PumpCallbacks(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                _manager.RunWaitCallbacks(TimeSpan.FromMilliseconds(150));
            }
            catch (Exception)
            {
                // The connection can drop mid-callback; OnDisconnected already reports that to callers.
            }
        }
    }

    private void OnConnected(SteamClient.ConnectedCallback callback) => _steamUser.LogOnAnonymous();

    private void OnDisconnected(SteamClient.DisconnectedCallback callback)
    {
        if (!_loggedOn)
        {
            _logOnTcs?.TrySetException(new SteamApiException("Steam cerró la conexión antes de completar el inicio de sesión anónimo."));
        }

        _loggedOn = false;
    }

    private void OnLoggedOn(SteamUser.LoggedOnCallback callback)
    {
        if (callback.Result == EResult.OK)
        {
            _logOnTcs?.TrySetResult(true);
        }
        else
        {
            _logOnTcs?.TrySetException(new SteamApiException($"No se pudo iniciar sesión anónima en Steam para PICS: {callback.Result}."));
        }
    }

    public async ValueTask DisposeAsync()
    {
        _pumpCts?.Cancel();

        if (_pumpTask != null)
        {
            try
            {
                await _pumpTask;
            }
            catch (Exception)
            {
                // Best-effort shutdown; nothing left to react to this.
            }
        }

        if (_client.IsConnected)
        {
            _client.Disconnect();
        }

        _pumpCts?.Dispose();
    }
}
