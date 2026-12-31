using System.Collections.Concurrent;
using System.Net.Sockets;

namespace EveCrucible.Network;

public sealed class EveClientSession : IAsyncDisposable
{
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly ConcurrentDictionary<string, (object? OldValue, object? NewValue)> _dirtyChanges = new();
    private readonly ConcurrentDictionary<string, object?> _values = new();
    private readonly ConcurrentDictionary<int, string> _boundObjects = new();

private int _handshakeAckSent;

public bool TryMarkHandshakeAckSent() =>
    Interlocked.CompareExchange(ref _handshakeAckSent, 1, 0) == 0;


    public EveClientSession(long sessionId, TcpClient client, NetworkStream stream, string remoteIp)
    {
        SessionId = sessionId;
        Client = client;
        Stream = stream;
        Address = string.IsNullOrWhiteSpace(remoteIp) ? "127.0.0.1" : remoteIp;
        ConnectedAtUtc = DateTime.UtcNow;
        LastActivityUtc = ConnectedAtUtc;
    }

    public long SessionId { get; }
    public TcpClient Client { get; }
    public NetworkStream Stream { get; }
    public string Address { get; set; }
    public string LanguageId { get; set; } = "EN";

    public long UserId { get; set; }
    public int UserType { get; set; } = 1;
    public long Role { get; set; }
    public long ClientId => UserId > 0 ? 1_000_000L * UserId + 888444L : 0L;

    public long? CharacterId { get; set; }
    public long? CorporationId { get; set; }
    public long? AllianceId { get; set; }
    public long? LocationId { get; set; }
    public long? SolarSystemId { get; set; }
    public long? StationId { get; set; }
    public long? ShipId { get; set; }
    public int? NodeId { get; set; }

    public DateTime ConnectedAtUtc { get; }
    public DateTime LastActivityUtc { get; set; }
    public CancellationTokenSource DisconnectCts { get; } = new();

    public bool IsAuthenticated => UserId > 0;

    public void Touch() => LastActivityUtc = DateTime.UtcNow;

    public void SetSessionValue(string key, object? value, bool trackChange = true)
    {
        object? previous = _values.TryGetValue(key, out var oldVal) ? oldVal : null;
        if (Equals(previous, value))
            return;

        _values[key] = value;
        if (trackChange)
        {
            if (_dirtyChanges.TryGetValue(key, out var existing))
                _dirtyChanges[key] = (existing.OldValue, value);
            else
                _dirtyChanges[key] = (previous, value);
        }
    }

    public IReadOnlyDictionary<string, object?> SnapshotValues() =>
        new Dictionary<string, object?>(_values);

    public Dictionary<string, (object? OldValue, object? NewValue)> DrainChanges()
    {
        var result = new Dictionary<string, (object? OldValue, object? NewValue)>(_dirtyChanges.Count);
        foreach (var key in _dirtyChanges.Keys.ToArray())
        {
            if (_dirtyChanges.TryRemove(key, out var change))
                result[key] = change;
        }
        return result;
    }

    public void BindObject(int objectId, string serviceOrType) =>
        _boundObjects[objectId] = serviceOrType;

    public bool UnbindObject(int objectId) =>
        _boundObjects.TryRemove(objectId, out _);

    public int[] ClearBoundObjects()
    {
        var ids = _boundObjects.Keys.ToArray();
        _boundObjects.Clear();
        return ids;
    }

    public async Task SendFrameAsync(byte[] frame, CancellationToken ct = default)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(DisconnectCts.Token, ct);
        await _writeLock.WaitAsync(linked.Token);
        try
        {
            await MachoFrameWriter.WriteFrameAsync(Stream, frame, linked.Token);
            await Stream.FlushAsync(CancellationToken.None);
            Touch();
        }
        finally
        {
            _writeLock.Release();
        }
    }

private int _disposed;

public async ValueTask DisposeAsync()
{
    if (Interlocked.Exchange(ref _disposed, 1) != 0)
        return;

    ClearBoundObjects();
    try { DisconnectCts.Cancel(); } catch { /* ignore */ }

    try
    {
        await _writeLock.WaitAsync();
        try
        {
            await Stream.DisposeAsync();
            Client.Dispose();
        }
        finally
        {
            _writeLock.Release();
        }
    }
    catch (ObjectDisposedException)
    {
        // Already torn down.
    }
    finally
    {
        _writeLock.Dispose();
        DisconnectCts.Dispose();
    }
}

}
