using System.Net;
using System.Net.Sockets;
using EveCrucible.Network;
using EveCrucible.Python;

namespace EveCrucible.Server;

public sealed class MainServer
{
    private readonly SessionRegistry _sessions = new();

    public SessionRegistry Sessions => _sessions;

    public async Task RunAsync(string? configPath = null, CancellationToken ct = default)
    {
        var config = ServerConfiguration.Load(configPath);
        var authenticator = new MariaDbAccountAuthenticator(
            config.BuildMySqlConnectionString(),
            config.AutoAccount,
            config.DefaultRole);

        int listenPort = int.TryParse(Environment.GetEnvironmentVariable("EVE_MACHO_PORT"), out var envPort)
            ? envPort
            : 26000;

        var listener = new MachoTcpServer(
            IPAddress.Any,
            listenPort,
            onClientConnected: (session, token) => OnClientConnectedAsync(session, config, token),
            onPlaceboReceived: async (session, token) =>
            {
                byte[] ack = PlaceboAckPacket.Build();
                await session.SendFrameAsync(ack, token);
                Console.WriteLine($"[TX PLACEBO_ACK] sessionId={session.SessionId} bytes={ack.Length}");
            },
            onQueueCheckReceived: async (session, token) =>
            {
                session.Touch();
                byte[] qcAck = PlaceboAckPacket.Build(); // or your QC/crypto ack builder if you have a dedicated one
                await session.SendFrameAsync(qcAck, token);
                Console.WriteLine($"[TX QC_ACK] sessionId={session.SessionId} bytes={qcAck.Length}");
            },
            onCryptoChallengeReceived: (session, payload, token) => OnCryptoChallengeAsync(session, authenticator, payload, token),
            onHandshakeResultReceived: async (session, token) =>
            {
                if (!session.IsAuthenticated)
                {
                    Console.WriteLine($"[AUTH] sessionId={session.SessionId} handshake result before auth; disconnecting");
                    await SessionRegistry.ForceDisconnectAsync(session, "Unauthenticated handshake result");
                    return;
                }

                //if (!session.TryMarkHandshakeAckSent())
                //    return;

                long clientId = session.ClientId != 0
                    ? session.ClientId
                    : 1_000_000L * session.UserId + 888444;
                string address = string.IsNullOrWhiteSpace(session.Address) ? "127.0.0.1" : session.Address;
                string languageId = string.IsNullOrWhiteSpace(session.LanguageId) ? "EN" : session.LanguageId;

                byte[] ack = CryptoHandshakeAckPacket.Build(
                    session.UserId,
                    clientId,
                    session.SessionId,
                    address,
                    languageId);

                await session.SendFrameAsync(ack, token);
                Console.WriteLine(
                    $"[TX CRYPTO_ACK] sessionId={session.SessionId} userId={session.UserId} " +
                    $"clientId={clientId} role={session.Role} lang={languageId} bytes={ack.Length}");

                byte[] initialState = MachoReplyBuilder.BuildSessionInitialStateNotification(
                    sessionId: session.SessionId,
                    userId: session.UserId,
                    clientId: clientId,
                    role: session.Role,
                    address: address,
                    languageId: languageId);

                Console.WriteLine(
                    $"[TX SESSION_INIT] sessionId={session.SessionId} userId={session.UserId} " +
                    $"bytes={initialState.Length} hex={Convert.ToHexString(initialState)}");

                await session.SendFrameAsync(initialState, token);
            },
            onMachoCallReceived: (session, call, token) => OnMachoCallAsync(session, config, call, token));

        Console.WriteLine($"[MAIN] Listening on {IPAddress.Any}:{listenPort}");
        await listener.RunAsync(ct);
    }

    private async Task OnCryptoChallengeAsync(
        EveClientSession session,
        MariaDbAccountAuthenticator authenticator,
        string payload,
        CancellationToken ct)
    {
        session.Touch();

        if (!TryParseChallengeCredentials(payload, out string username, out string passwordHash))
        {
            Console.WriteLine($"[AUTH] sessionId={session.SessionId} could not parse credentials from challenge");
            return;
        }

        AccountAuthResult auth = await authenticator.AuthenticateAsync(username, passwordHash, ct);
        if (!auth.IsAuthenticated)
        {
            Console.WriteLine($"[AUTH FAIL] sessionId={session.SessionId} user={username}: {auth.Reason}");

            byte[] errorFrame = AuthErrorPacket.BuildMachoErrorPacket(
                reason: auth.Reason,
                reasonCode: "LOGIN_AUTH_FAILED",
                sourceNodeId: 1,
                destClientId: 0);

            await session.SendFrameAsync(errorFrame, ct);
            Console.WriteLine($"[TX AUTH_ERR] sessionId={session.SessionId} bytes={errorFrame.Length}");
            return;
        }

        session.UserId = auth.UserId;
        session.Role = auth.Role;
        _sessions.BindUser(auth.UserId, session, kickExisting: true);

        Console.WriteLine($"[AUTH OK] sessionId={session.SessionId} userId={auth.UserId} role={auth.Role}");

        long clientId = session.ClientId != 0
            ? session.ClientId
            : 1_000_000L * session.UserId + 888444;
        string address = string.IsNullOrWhiteSpace(session.Address) ? "127.0.0.1" : session.Address;
        string languageId = string.IsNullOrWhiteSpace(session.LanguageId) ? "EN" : session.LanguageId;

        byte[] authVersion = AuthVersionPacket.Build(2);
        await session.SendFrameAsync(authVersion, ct);
        Console.WriteLine($"[TX AUTH_VERSION] sessionId={session.SessionId} bytes={authVersion.Length}");

        byte[] handshake = CryptoServerHandshakePacket.Build(
            clusterUserCount: 0,
            queuePosition: 1,
            serverChallenge: string.Empty,
            imageServerUrl: string.Empty);

        await session.SendFrameAsync(handshake, ct);
        Console.WriteLine(
            $"[TX CRYPTO_SHAKE] sessionId={session.SessionId} userId={session.UserId} " +
            $"bytes={handshake.Length} hex={Convert.ToHexString(handshake)}");
    }

    private static bool TryParseChallengeCredentials(string payload, out string username, out string passwordHash)
    {
        username = string.Empty;
        passwordHash = string.Empty;

        string[] lines = payload.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];

            if (line.StartsWith("Key:", StringComparison.OrdinalIgnoreCase))
            {
                string key = UnwrapValue(line["Key:".Length..]);
                if (i + 1 < lines.Length && lines[i + 1].StartsWith("Val:", StringComparison.OrdinalIgnoreCase))
                {
                    string val = UnwrapValue(lines[i + 1]["Val:".Length..]);
                    if (key.Equals("user_name", StringComparison.OrdinalIgnoreCase))
                        username = val;
                    else if (key.Equals("user_password_hash", StringComparison.OrdinalIgnoreCase))
                        passwordHash = val;
                }
                continue;
            }

            if (line.StartsWith("user_name", StringComparison.OrdinalIgnoreCase) ||
                line.StartsWith("\"user_name\"", StringComparison.OrdinalIgnoreCase))
            {
                username = ExtractInlineValue(line);
            }
            else if (line.StartsWith("user_password_hash", StringComparison.OrdinalIgnoreCase) ||
                     line.StartsWith("\"user_password_hash\"", StringComparison.OrdinalIgnoreCase))
            {
                passwordHash = ExtractInlineValue(line);
            }
        }

        return !string.IsNullOrWhiteSpace(username) && !string.IsNullOrWhiteSpace(passwordHash);

        static string ExtractInlineValue(string line)
        {
            int idx = line.IndexOfAny(['=', ':']);
            return idx >= 0 ? UnwrapValue(line[(idx + 1)..]) : UnwrapValue(line);
        }

        static string UnwrapValue(string raw)
        {
            string s = raw.Trim().TrimEnd(',');
            if (s.StartsWith("W\"", StringComparison.Ordinal))
                s = s[1..];
            return s.Trim('"');
        }
    }

    private static async Task<bool> OnMachoCallAsync(
        EveClientSession session,
        ServerConfiguration config,
        MachoCallContext call,
        CancellationToken ct)
    {
        session.Touch();

        byte[]? reply = call.Method switch
        {
            "GetInitVals" => BuildInitValsReply(session, call),
            "GetCharactersToSelect" => await BuildCharactersReplyAsync(session, config, call, ct),
            "MachoBindObject" => HandleBindObject(session, call),
            _ => null
        };

        if (reply is null)
            return false;

        await session.SendFrameAsync(reply, ct);
        return true;
    }

    private static async Task OnClientConnectedAsync(
        EveClientSession session,
        ServerConfiguration config,
        CancellationToken ct)
    {
        session.Touch();

        byte[] versionFrame = VersionExchangePacket.Build(); // adjust to actual method name/args
        await session.SendFrameAsync(versionFrame, ct);
        Console.WriteLine($"[TX VER] sessionId={session.SessionId} bytes={versionFrame.Length}");
    }

    private void OnAuthCompleted(
        EveClientSession session,
        AccountAuthResult auth,
        string languageId)
    {
        session.LanguageId = string.IsNullOrWhiteSpace(languageId) ? "EN" : languageId;
        session.Role = auth.Role;
        session.SetSessionValue("role", auth.Role, trackChange: false);
        session.SetSessionValue("address", session.Address, trackChange: false);
        session.SetSessionValue("languageID", session.LanguageId, trackChange: false);

        // Binds userId + clientId and kicks/replaces any prior active session
        _sessions.BindUser(auth.UserId, session, kickExisting: true);
    }

    private static byte[] BuildInitValsReply(EveClientSession session, MachoCallContext call)
    {
        return MachoReplyBuilder.BuildGetInitValsReply(
            call.Source,
            call.Dest,
            call.CallId,
            userId: session.UserId);
    }

    private static async Task<byte[]> BuildCharactersReplyAsync(
        EveClientSession session,
        ServerConfiguration config,
        MachoCallContext call,
        CancellationToken ct)
    {
        if (!session.IsAuthenticated)
            return MachoReplyBuilder.BuildCallReply(call.Source, call.Dest, call.CallId, new PyList([]), userId: 0);

        PyRep rowset = await LoadCharactersRowsetAsync(config, session.UserId, ct);
        return MachoReplyBuilder.BuildCallReply(call.Source, call.Dest, call.CallId, rowset, userId: session.UserId);
    }

    private static byte[]? HandleBindObject(EveClientSession session, MachoCallContext call)
    {
        // Track bound object IDs on `session` so disconnect/ReleaseObject can clean them up.
        return null;
    }

    private void OnClientDisconnected(EveClientSession session)
    {
        int[] unboundIds = session.ClearBoundObjects();
        _sessions.Remove(session);

        Console.WriteLine(
            $"[SESSION] Disconnected sessionId={session.SessionId} userId={session.UserId} unbound={unboundIds.Length}");
    }

    private static Task<PyRep> LoadCharactersRowsetAsync(
        ServerConfiguration config,
        long accountId,
        CancellationToken ct)
        => throw new NotImplementedException("Move existing LoadCharactersRowsetAsync body here.");
}
