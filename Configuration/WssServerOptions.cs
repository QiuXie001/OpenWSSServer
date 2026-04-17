namespace WssServer.Configuration;

public sealed class WssServerOptions
{
    public string RoutePath { get; set; } = "/ws";
    public int MaxConnections { get; set; } = 10000;
    public int MaxConnectionsPerIp { get; set; } = 100;
    public int HandshakeRateLimitPerMinute { get; set; } = 120;
    public int MaxMessageBytes { get; set; } = 16384;
    public int IdleTimeoutSeconds { get; set; } = 120;
    public int KeepAliveSeconds { get; set; } = 30;
    public AckOptions Ack { get; set; } = new();
    public AuthOptions Auth { get; set; } = new();
}

public sealed class AckOptions
{
    public int RetryIntervalSeconds { get; set; } = 5;
    public int MaxRetries { get; set; } = 3;
}

public sealed class AuthOptions
{
    public bool RequireSignature { get; set; } = true;
    public string SharedSecret { get; set; } = "replace-with-strong-secret";
    public int TimestampSkewSeconds { get; set; } = 300;
    public int NonceTtlSeconds { get; set; } = 600;
}
