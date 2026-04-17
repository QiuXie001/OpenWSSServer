using System.Collections.Concurrent;
using WssServer.Configuration;
using WssServer.Domain;

namespace WssServer.Services;

public sealed class AckDeliveryTracker : IAckDeliveryTracker
{
    private readonly ConcurrentDictionary<string, PendingDelivery> _pending = new(StringComparer.Ordinal);

    public void Track(PendingDelivery delivery)
    {
        _pending[delivery.DeliveryId] = delivery;
    }

    public bool TryAck(string deliveryId)
    {
        return _pending.TryRemove(deliveryId, out _);
    }

    public IReadOnlyList<PendingDelivery> TakeDue(DateTimeOffset nowUtc)
    {
        return _pending.Values.Where(x => x.NextRetryUtc <= nowUtc).ToList();
    }

    public void OnRetried(string deliveryId, AckOptions options, DateTimeOffset nowUtc)
    {
        if (!_pending.TryGetValue(deliveryId, out var delivery))
        {
            return;
        }

        delivery.RetryCount++;
        delivery.NextRetryUtc = nowUtc.AddSeconds(options.RetryIntervalSeconds);
    }

    public bool ShouldDisconnectForRetryOverflow(PendingDelivery delivery, AckOptions options)
    {
        return delivery.RetryCount >= options.MaxRetries;
    }

    public void RemoveBySession(string sessionId)
    {
        var ids = _pending.Values
            .Where(x => x.RecipientSessionId == sessionId)
            .Select(x => x.DeliveryId)
            .ToArray();

        foreach (var id in ids)
        {
            _pending.TryRemove(id, out _);
        }
    }
}
