using System.Net.WebSockets;

namespace WssServer.Domain;

public sealed class ClientSession
{
    public required string SessionId { get; init; }
    public required string Identity { get; init; }
    public required ClientType ClientType { get; init; }
    public required string IpAddress { get; init; }
    public required WebSocket Socket { get; init; }
    public DateTimeOffset LastSeenUtc { get; set; } = DateTimeOffset.UtcNow;
}
