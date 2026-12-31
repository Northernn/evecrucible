using System.Collections.Concurrent;

namespace EveCrucible.Network;

public sealed class SessionRegistry
{
    private long _nextSessionId = 1000L;
    private readonly ConcurrentDictionary<long, EveClientSession> _bySessionId = new();
    private readonly ConcurrentDictionary<long, EveClientSession> _byUserId = new();
    private readonly ConcurrentDictionary<long, EveClientSession> _byCharacterId = new();

    public long AllocateSessionId() => Interlocked.Increment(ref _nextSessionId);

    public void RegisterConnection(EveClientSession session) =>
        _bySessionId[session.SessionId] = session;

    public EveClientSession? BindUser(long userId, EveClientSession session, bool kickExisting = true)
    {
        session.UserId = userId;
        session.SetSessionValue("userid", userId, trackChange: false);
        session.SetSessionValue("clientID", session.ClientId, trackChange: false);

        EveClientSession? previous = null;
        if (_byUserId.TryGetValue(userId, out var existing) && !ReferenceEquals(existing, session))
        {
            previous = existing;
            if (kickExisting)
                _ = ForceDisconnectAsync(existing, "Logged in from another location.");
        }

        _byUserId[userId] = session;
        return previous;
    }

    public void BindCharacter(long characterId, EveClientSession session)
    {
        session.CharacterId = characterId;
        session.SetSessionValue("charid", characterId);
        _byCharacterId[characterId] = session;
    }

    public EveClientSession? GetBySessionId(long sessionId) =>
        _bySessionId.TryGetValue(sessionId, out var s) ? s : null;

    public EveClientSession? GetByUserId(long userId) =>
        _byUserId.TryGetValue(userId, out var s) ? s : null;

    public EveClientSession? GetByCharacterId(long characterId) =>
        _byCharacterId.TryGetValue(characterId, out var s) ? s : null;

    public IReadOnlyCollection<EveClientSession> AllSessions() => _bySessionId.Values.ToArray();

    public void Remove(EveClientSession session)
    {
        _bySessionId.TryRemove(session.SessionId, out _);

        if (session.UserId > 0 && _byUserId.TryGetValue(session.UserId, out var byUser) && ReferenceEquals(byUser, session))
            _byUserId.TryRemove(session.UserId, out _);

        if (session.CharacterId is long charId && _byCharacterId.TryGetValue(charId, out var byChar) && ReferenceEquals(byChar, session))
            _byCharacterId.TryRemove(charId, out _);
    }

    public static async Task ForceDisconnectAsync(EveClientSession session, string reason)
    {
        Console.WriteLine($"[SESSION] Kicking sessionId={session.SessionId} userId={session.UserId}: {reason}");
        try { session.DisconnectCts.Cancel(); } catch { /* ignore */ }
        try { session.Client.Close(); } catch { /* ignore */ }
        await Task.CompletedTask;
    }
}
