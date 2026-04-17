namespace WssServer.Domain;

public sealed class PendingDelivery
{
    public required string DeliveryId { get; init; }
    public required string RecipientSessionId { get; init; }
    public required byte[] MessageBytes { get; init; }
    public int RetryCount { get; set; }
    public DateTimeOffset NextRetryUtc { get; set; }
}
