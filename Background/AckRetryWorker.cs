using System.Net.WebSockets;
using Microsoft.Extensions.Options;
using WssServer.Configuration;
using WssServer.Services;

namespace WssServer.Background;

public sealed class AckRetryWorker(
    IAckDeliveryTracker ackDeliveryTracker,
    ISessionManager sessionManager,
    IOptions<WssServerOptions> options,
    ILogger<AckRetryWorker> logger) : BackgroundService
{
    private readonly WssServerOptions _options = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var now = DateTimeOffset.UtcNow;
            var dueDeliveries = ackDeliveryTracker.TakeDue(now);

            foreach (var delivery in dueDeliveries)
            {
                if (ackDeliveryTracker.ShouldDisconnectForRetryOverflow(delivery, _options.Ack))
                {
                    await DisconnectSessionAsync(delivery.RecipientSessionId, "ACK timeout exceeded");
                    continue;
                }

                var session = sessionManager.GetBySessionId(delivery.RecipientSessionId);
                if (session is null || session.Socket.State != WebSocketState.Open)
                {
                    ackDeliveryTracker.RemoveBySession(delivery.RecipientSessionId);
                    continue;
                }

                await session.Socket.SendAsync(delivery.MessageBytes, WebSocketMessageType.Text, true, stoppingToken);
                ackDeliveryTracker.OnRetried(delivery.DeliveryId, _options.Ack, now);
            }

            await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
        }
    }

    private async Task DisconnectSessionAsync(string sessionId, string reason)
    {
        var session = sessionManager.GetBySessionId(sessionId);
        if (session is null)
        {
            return;
        }

        if (session.Socket.State == WebSocketState.Open)
        {
            await session.Socket.CloseAsync(WebSocketCloseStatus.PolicyViolation, reason, CancellationToken.None);
        }

        ackDeliveryTracker.RemoveBySession(sessionId);
        sessionManager.RemoveSession(sessionId);
        logger.LogWarning("Session disconnected for ACK timeout. session={SessionId}", sessionId);
    }
}
