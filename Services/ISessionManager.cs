using WssServer.Configuration;
using WssServer.Domain;

namespace WssServer.Services;

public interface ISessionManager
{
    bool TryAcceptConnection(string ipAddress, WssServerOptions options, out string reason);
    void AddSession(ClientSession session);
    void RemoveSession(string sessionId);
    void TouchSession(string sessionId);
    IReadOnlyList<ClientSession> GetTargetSessions(string identity, string target, ClientType senderType, string excludeSessionId);
    IReadOnlyList<ClientSession> GetIdleSessions(DateTimeOffset cutoffUtc);
    ClientSession? GetBySessionId(string sessionId);
}
