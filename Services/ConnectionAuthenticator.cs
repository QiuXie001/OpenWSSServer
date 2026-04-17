using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using WssServer.Configuration;
using WssServer.Domain;

namespace WssServer.Services;

public sealed class ConnectionAuthenticator(IOptions<WssServerOptions> options) : IConnectionAuthenticator
{
    private readonly WssServerOptions _options = options.Value;
    private readonly Dictionary<string, DateTimeOffset> _nonceCache = new(StringComparer.Ordinal);
    private readonly object _nonceLock = new();

    public bool TryAuthenticate(Microsoft.AspNetCore.Http.IQueryCollection query, out string error, out string identity, out ClientType clientType)
    {
        error = string.Empty;
        identity = string.Empty;
        clientType = default;

        if (!TryReadClientType(query, out clientType))
        {
            error = "Invalid clientType. use miniapp/web.";
            return false;
        }

        identity = query["identity"].ToString().Trim();
        if (string.IsNullOrWhiteSpace(identity))
        {
            error = "Missing identity.";
            return false;
        }

        if (!_options.Auth.RequireSignature)
        {
            return true;
        }

        var timestampRaw = query["ts"].ToString();
        var nonce = query["nonce"].ToString();
        var signature = query["sign"].ToString();

        if (!long.TryParse(timestampRaw, out var unixSeconds))
        {
            error = "Invalid ts.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(nonce) || string.IsNullOrWhiteSpace(signature))
        {
            error = "Missing nonce/sign.";
            return false;
        }

        var now = DateTimeOffset.UtcNow;
        var ts = DateTimeOffset.FromUnixTimeSeconds(unixSeconds);
        var skew = Math.Abs((now - ts).TotalSeconds);
        if (skew > _options.Auth.TimestampSkewSeconds)
        {
            error = "Timestamp expired.";
            return false;
        }

        var nonceKey = $"{identity}:{nonce}";
        lock (_nonceLock)
        {
            CleanupNonceCache(now);
            if (_nonceCache.ContainsKey(nonceKey))
            {
                error = "Nonce already used.";
                return false;
            }

            _nonceCache[nonceKey] = now;
        }

        var raw = $"{clientType.ToString().ToLowerInvariant()}|{identity}|{timestampRaw}|{nonce}";
        var expected = ComputeHmac(raw, _options.Auth.SharedSecret);
        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(expected),
                Encoding.UTF8.GetBytes(signature)))
        {
            error = "Invalid sign.";
            return false;
        }

        return true;
    }

    private static bool TryReadClientType(Microsoft.AspNetCore.Http.IQueryCollection query, out ClientType clientType)
    {
        var raw = query["clientType"].ToString().Trim().ToLowerInvariant();
        clientType = raw switch
        {
            "miniapp" => ClientType.MiniApp,
            "web" => ClientType.Web,
            _ => default
        };

        return clientType != default;
    }

    private static string ComputeHmac(string payload, string secret)
    {
        var key = Encoding.UTF8.GetBytes(secret);
        var body = Encoding.UTF8.GetBytes(payload);
        using var hmac = new HMACSHA256(key);
        return Convert.ToHexString(hmac.ComputeHash(body)).ToLowerInvariant();
    }

    private void CleanupNonceCache(DateTimeOffset now)
    {
        var ttl = TimeSpan.FromSeconds(_options.Auth.NonceTtlSeconds);
        var toRemove = _nonceCache.Where(x => now - x.Value > ttl).Select(x => x.Key).ToArray();
        foreach (var key in toRemove)
        {
            _nonceCache.Remove(key);
        }
    }
}
