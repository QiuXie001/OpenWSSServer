using System.Collections.Concurrent;
using WssServer.Configuration;
using WssServer.Domain;

namespace WssServer.Services;

public sealed class SessionManager : ISessionManager
{
    private readonly ConcurrentDictionary<string, ClientSession> _sessions = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, byte>> _identityIndex = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, ConcurrentQueue<DateTimeOffset>> _ipHandshakeEvents = new(StringComparer.Ordinal);

    public bool TryAcceptConnection(string ipAddress, WssServerOptions options, out string reason)
    {
        reason = string.Empty;
        var now = DateTimeOffset.UtcNow;

        if (_sessions.Count >= options.MaxConnections)
        {
            reason = "Server connection limit reached.";
            return false;
        }

        var currentIpCount = _sessions.Values.Count(x => x.IpAddress == ipAddress);
        if (currentIpCount >= options.MaxConnectionsPerIp)
        {
            reason = "IP connection limit reached.";
            return false;
        }

        var queue = _ipHandshakeEvents.GetOrAdd(ipAddress, _ => new ConcurrentQueue<DateTimeOffset>());
        queue.Enqueue(now);
        while (queue.TryPeek(out var first) && now - first > TimeSpan.FromMinutes(1))
        {
            queue.TryDequeue(out _);
        }

        if (queue.Count > options.HandshakeRateLimitPerMinute)
        {
            reason = "Handshake rate limit exceeded.";
            return false;
        }

        return true;
    }

    public void AddSession(ClientSession session)
    {
        _sessions[session.SessionId] = session;
        var index = _identityIndex.GetOrAdd(session.Identity, _ => new ConcurrentDictionary<string, byte>(StringComparer.Ordinal));
        index[session.SessionId] = 0;
    }

    public void RemoveSession(string sessionId)
    {
        if (!_sessions.TryRemove(sessionId, out var session))
        {
            return;
        }

        if (!_identityIndex.TryGetValue(session.Identity, out var ids))
        {
            return;
        }

        ids.TryRemove(sessionId, out _);
        if (ids.IsEmpty)
        {
            _identityIndex.TryRemove(session.Identity, out _);
        }
    }

    public void TouchSession(string sessionId)
    {
        if (_sessions.TryGetValue(sessionId, out var session))
        {
            session.LastSeenUtc = DateTimeOffset.UtcNow;
        }
    }

    public IReadOnlyList<ClientSession> GetTargetSessions(string identity, string target, ClientType senderType, string excludeSessionId)
    {
        if (!_identityIndex.TryGetValue(identity, out var ids))
        {
            return [];
        }

        var targetType = ResolveTargetType(target, senderType);
        var result = new List<ClientSession>();

        foreach (var id in ids.Keys)
        {
            if (id == excludeSessionId)
            {
                continue;
            }

            if (!_sessions.TryGetValue(id, out var session))
            {
                continue;
            }

            if (targetType is not null && session.ClientType != targetType.Value)
            {
                continue;
            }

            result.Add(session);
        }

        return result;
    }

    public IReadOnlyList<ClientSession> GetIdleSessions(DateTimeOffset cutoffUtc)
    {
        return _sessions.Values.Where(x => x.LastSeenUtc < cutoffUtc).ToList();
    }

    public ClientSession? GetBySessionId(string sessionId)
    {
        _sessions.TryGetValue(sessionId, out var session);
        return session;
    }

    private static ClientType? ResolveTargetType(string target, ClientType senderType)
    {
        var value = target.Trim().ToLowerInvariant();
        return value switch
        {
            "miniapp" => ClientType.MiniApp,
            "web" => ClientType.Web,
            "all" => null,
            _ => senderType == ClientType.MiniApp ? ClientType.Web : ClientType.MiniApp
        };
    }
}
