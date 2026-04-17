using System.Text.Json;
using System.Text.Json.Serialization;

namespace WssServer.Domain;

public sealed class InboundMessage
{
    [JsonPropertyName("type")]
    public string Type { get; set; } = string.Empty;

    [JsonPropertyName("target")]
    public string? Target { get; set; }

    [JsonPropertyName("deliveryId")]
    public string? DeliveryId { get; set; }

    [JsonPropertyName("requireAck")]
    public bool RequireAck { get; set; } = true;

    [JsonPropertyName("payload")]
    public JsonElement Payload { get; set; }
}
