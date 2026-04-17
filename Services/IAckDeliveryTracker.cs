using WssServer.Configuration;
using WssServer.Domain;

namespace WssServer.Services;

public interface IAckDeliveryTracker
{
    void Track(PendingDelivery delivery);
    bool TryAck(string deliveryId);
    IReadOnlyList<PendingDelivery> TakeDue(DateTimeOffset nowUtc);
    void OnRetried(string deliveryId, AckOptions options, DateTimeOffset nowUtc);
    bool ShouldDisconnectForRetryOverflow(PendingDelivery delivery, AckOptions options);
    void RemoveBySession(string sessionId);
}
