using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using EveCrucible.Python;

namespace EveCrucible.Network;

public sealed class MachoTcpServer(
    IPAddress address,
    int port,
    SessionRegistry? sessions = null,
    Func<EveClientSession, CancellationToken, Task>? onClientConnected = null,
    Func<EveClientSession, CancellationToken, Task>? onPlaceboReceived = null,
    Func<EveClientSession, CancellationToken, Task>? onQueueCheckReceived = null,
    Func<EveClientSession, string, CancellationToken, Task>? onCryptoChallengeReceived = null,
    Func<EveClientSession, CancellationToken, Task>? onHandshakeResultReceived = null,
    Func<EveClientSession, MachoCallContext, CancellationToken, Task<bool>>? onMachoCallReceived = null,
    Action<EveClientSession>? onClientDisconnected = null) : IAsyncDisposable
{
    private readonly TcpListener _listener = new(address, port);
    private readonly SessionRegistry _sessions = sessions ?? new SessionRegistry();
    private int _activeClients;

    public int ActiveClients => Volatile.Read(ref _activeClients);
    public SessionRegistry Sessions => _sessions;

    public ValueTask DisposeAsync()
    {
        _listener.Stop();
        return ValueTask.CompletedTask;
    }

    public async Task RunAsync(CancellationToken ct)
    {
        _listener.Start();
        Console.WriteLine($"Listening on {_listener.LocalEndpoint}");

        try
        {
            while (!ct.IsCancellationRequested)
            {
                var client = await _listener.AcceptTcpClientAsync(ct);
                _ = Task.Run(() => HandleClientAsync(client, ct), ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Clean shutdown requested.
        }
        finally
        {
            _listener.Stop();
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken ct)
    {
        Interlocked.Increment(ref _activeClients);

        client.NoDelay = true;
        NetworkStream stream = client.GetStream();
        string remoteIp = (client.Client.RemoteEndPoint as IPEndPoint)?.Address.ToString() ?? "127.0.0.1";
        long sessionId = _sessions.AllocateSessionId();
        var session = new EveClientSession(sessionId, client, stream, remoteIp);
        _sessions.RegisterConnection(session);

        Console.WriteLine($"[CONN] {client.Client.RemoteEndPoint} sessionId={session.SessionId} ip={remoteIp}");

        string? vipKey = null;
        DateTime? authOkUtc = null;
        int frameIndex = 0;

        try
        {
            if (onClientConnected is not null)
                await onClientConnected(session, ct);

            var lenBuf = new byte[4];
            while (!ct.IsCancellationRequested && !session.DisconnectCts.IsCancellationRequested)
            {
                if (!await ReadExactAsync(stream, lenBuf, ct))
                {
                    Console.WriteLine(
                        $"[EOF] {client.Client.RemoteEndPoint} sessionId={session.SessionId} " +
                        $"frames={frameIndex} auth={session.IsAuthenticated} userId={session.UserId} " +
                        $"sinceAuthMs={ElapsedMs(authOkUtc)} closed before next header");
                    break;
                }

                int length = BinaryPrimitives.ReadInt32LittleEndian(lenBuf);
                if (length <= 0 || length > 16 * 1024 * 1024)
                {
                    Console.WriteLine(
                        $"[BAD_LEN] sessionId={session.SessionId} hdrHex={Convert.ToHexString(lenBuf)} len={length}");
                    throw new InvalidDataException($"Invalid frame length: {length}");
                }

                var payload = new byte[length];
                if (!await ReadExactAsync(stream, payload, ct))
                {
                    Console.WriteLine(
                        $"[EOF] {client.Client.RemoteEndPoint} sessionId={session.SessionId} " +
                        $"frames={frameIndex} closed mid-payload ({length}B)");
                    break;
                }

                frameIndex++;
                session.Touch();

                Console.WriteLine(
                    $"[RX #{frameIndex} {length}B] sessionId={session.SessionId} " +
                    $"hdr={Convert.ToHexString(lenBuf)} hex={HexHeadTail(payload)} " +
                    $"auth={session.IsAuthenticated} userId={session.UserId} clientId={session.ClientId}");

                var logged = FrameDecoder.DecodeForLog(payload);
                Console.WriteLine(logged);

                bool wasAuth = session.IsAuthenticated;
                var (handled, updatedVipKey) = await TryHandleHandshakeLogAsync(
                    session,
                    logged,
                    vipKey,
                    onPlaceboReceived,
                    onQueueCheckReceived,
                    onCryptoChallengeReceived,
                    onHandshakeResultReceived,
                    ct);
                vipKey = updatedVipKey;

                if (!wasAuth && session.IsAuthenticated)
                {
                    authOkUtc = DateTime.UtcNow;
                    Console.WriteLine(
                        $"[STATE_POST_AUTH] sessionId={session.SessionId} userId={session.UserId} " +
                        $"clientId={session.ClientId} role={session.Role} lang={session.LanguageId} addr={session.Address}");
                }

                if (handled)
                    continue;

                if (!FrameDecoder.TryDecodeRoot(payload, out var root, out string? decodeError) || root is null)
                {
                    Console.WriteLine(
                        $"[DECODE ERR] sessionId={session.SessionId} frame=#{frameIndex} " +
                        $"err={decodeError ?? "null root"} hex={HexHeadTail(payload, 64, 16)}");
                    continue;
                }

                string? method = MachoReplyBuilder.ExtractMethodName(root);

                Console.WriteLine(string.IsNullOrEmpty(method)
                    ? $"[RX ROOT] sessionId={session.SessionId} type={root.GetType().Name}"
                    : $"[RX CALL] sessionId={session.SessionId} method={method}");

                if (string.IsNullOrEmpty(method))
                    Console.WriteLine($"[RX RAW] sessionId={session.SessionId} {root}");

                if (MachoReplyBuilder.TryExtractGetInitVals(root, out var srcAddr, out var dstAddr, out var callId))
                {
                    long? currentUserId = session.IsAuthenticated ? session.UserId : null;
                    byte[] reply = MachoReplyBuilder.BuildGetInitValsReply(srcAddr, dstAddr, callId, userId: currentUserId);

                    Console.WriteLine(
                        $"[TX GetInitValsRsp {reply.Length}B] callId={callId} sessionId={session.SessionId} " +
                        $"userId={currentUserId?.ToString() ?? "null"} hex={HexHeadTail(reply, 64, 16)}");
                    await session.SendFrameAsync(reply, ct);
                    continue;
                }

                if (onMachoCallReceived is not null)
                {
                    var callContext = new MachoCallContext(
                        Method: method ?? string.Empty,
                        CallId: 0L,
                        Source: root,
                        Dest: root,
                        Payload: root);

                    if (await onMachoCallReceived(session, callContext, ct))
                        continue;
                }

                if (IsVersionEchoTuple(logged))
                    continue;

                Console.WriteLine(
                    $"[RX UNHANDLED] sessionId={session.SessionId} root={root.GetType().Name} " +
                    $"auth={session.IsAuthenticated}");
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested || session.DisconnectCts.IsCancellationRequested)
        {
            Console.WriteLine(
                $"[STOP] sessionId={session.SessionId} frames={frameIndex} auth={session.IsAuthenticated} " +
                $"ctCancel={ct.IsCancellationRequested} sessCancel={session.DisconnectCts.IsCancellationRequested}");
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException)
        {
            var baseEx = ex.GetBaseException();
            var sockErr = (ex as SocketException)?.SocketErrorCode
                ?? (baseEx as SocketException)?.SocketErrorCode;

            Console.WriteLine(
                $"[DISC] sessionId={session.SessionId} frames={frameIndex} " +
                $"auth={session.IsAuthenticated} userId={session.UserId} sinceAuthMs={ElapsedMs(authOkUtc)} " +
                $"exType={ex.GetType().Name} baseType={baseEx.GetType().Name} " +
                $"sockErr={sockErr?.ToString() ?? "n/a"} hresult=0x{ex.HResult:X8} msg={baseEx.Message}");
        }
        catch (Exception ex)
        {
            Console.WriteLine(
                $"[CLIENT ERR] sessionId={session.SessionId} frames={frameIndex} " +
                $"auth={session.IsAuthenticated} sinceAuthMs={ElapsedMs(authOkUtc)} {ex}");
        }
        finally
        {
            try { onClientDisconnected?.Invoke(session); } catch (Exception ex) { Console.WriteLine($"[DISCONN_CB_ERR] {ex.Message}"); }
            _sessions.Remove(session);
            await session.DisposeAsync();
            Interlocked.Decrement(ref _activeClients);
        }
    }

    private static async Task<(bool Handled, string? VipKey)> TryHandleHandshakeLogAsync(
        EveClientSession session,
        string logged,
        string? vipKey,
        Func<EveClientSession, CancellationToken, Task>? onPlaceboReceived,
        Func<EveClientSession, CancellationToken, Task>? onQueueCheckReceived,
        Func<EveClientSession, string, CancellationToken, Task>? onCryptoChallengeReceived,
        Func<EveClientSession, CancellationToken, Task>? onHandshakeResultReceived,
        CancellationToken ct)
    {
        if (logged.Contains("\"QC\"", StringComparison.Ordinal))
        {
            Console.WriteLine($"[QC] sessionId={session.SessionId} cbNull={onQueueCheckReceived is null}");
            if (onQueueCheckReceived is not null)
                await onQueueCheckReceived(session, ct);
            return (true, vipKey);
        }

        if (logged.Contains("\"VK\"", StringComparison.Ordinal))
        {
            var lines = logged.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            for (int i = 0; i < lines.Length - 1; i++)
            {
                if (lines[i] == "\"VK\"")
                {
                    var parsedKey = lines[i + 1].Trim('"');
                    Console.WriteLine($"[VK] sessionId={session.SessionId} vipKey={parsedKey}");
                    return (true, parsedKey);
                }
            }
        }

        if (logged.Contains("\"placebo\"", StringComparison.Ordinal))
        {
            Console.WriteLine($"[PLACEBO] sessionId={session.SessionId} cbNull={onPlaceboReceived is null}");
            if (onPlaceboReceived is not null)
                await onPlaceboReceived(session, ct);
            return (true, vipKey);
        }

        if (logged.Contains("\"user_password_hash\"", StringComparison.Ordinal))
        {
            Console.WriteLine($"[AUTH ENTER] sessionId={session.SessionId} cbNull={onCryptoChallengeReceived is null}");
            if (onCryptoChallengeReceived is not null)
                await onCryptoChallengeReceived(session, logged, ct);
            Console.WriteLine(
                $"[AUTH EXIT] sessionId={session.SessionId} auth={session.IsAuthenticated} " +
                $"userId={session.UserId} clientId={session.ClientId}");
            return (true, vipKey);
        }

	if (session.IsAuthenticated &&
            logged.StartsWith("Tuple[", StringComparison.Ordinal) &&
            !logged.Contains("exceptions.", StringComparison.Ordinal) &&
            !logged.Contains("GPSTransportClosed", StringComparison.Ordinal) &&
            session.TryMarkHandshakeAckSent())
        {
            Console.WriteLine($"[HANDSHAKE_RESULT] sessionId={session.SessionId} cbNull={onHandshakeResultReceived is null}");
            if (onHandshakeResultReceived is not null)
                await onHandshakeResultReceived(session, ct);
            return (true, vipKey);
        }

        return (false, vipKey);
    }

    private static bool IsVersionEchoTuple(string logged) =>
        logged.Contains("EVE-EVE-TRANQUILITY@ccp", StringComparison.Ordinal) &&
        logged.Contains("Int(320)", StringComparison.Ordinal);

    private static string HexHeadTail(ReadOnlySpan<byte> data, int head = 32, int tail = 12)
    {
        int hLen = Math.Min(data.Length, head);
        string headHex = Convert.ToHexString(data[..hLen]);
        if (data.Length <= head)
            return headHex;

        int tLen = Math.Min(data.Length - head, tail);
        string tailHex = Convert.ToHexString(data[^tLen..]);
        return $"{headHex}..({data.Length}B)..{tailHex}";
    }

    private static string ElapsedMs(DateTime? sinceUtc) =>
        sinceUtc is null ? "n/a" : ((long)(DateTime.UtcNow - sinceUtc.Value).TotalMilliseconds).ToString();

    private static async Task<bool> ReadExactAsync(NetworkStream stream, byte[] buffer, CancellationToken ct)
    {
        int offset = 0;
        while (offset < buffer.Length)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(offset), ct);
            if (read == 0)
                return false;
            offset += read;
        }
        return true;
    }
}
