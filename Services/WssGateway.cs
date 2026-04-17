using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using WssServer.Configuration;
using WssServer.Domain;

namespace WssServer.Services;

public sealed class WssGateway(
    IOptions<WssServerOptions> options,
    IConnectionAuthenticator authenticator,
    ISessionManager sessionManager,
    IAckDeliveryTracker ackDeliveryTracker,
    ILogger<WssGateway> logger)
{
    private readonly WssServerOptions _options = options.Value;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task HandleAsync(HttpContext context)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsync("WebSocket request expected.");
            return;
        }

        var ipAddress = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        if (!sessionManager.TryAcceptConnection(ipAddress, _options, out var rejectReason))
        {
            context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            await context.Response.WriteAsync(rejectReason);
            return;
        }

        if (!authenticator.TryAuthenticate(context.Request.Query, out var authError, out var identity, out var clientType))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsync(authError);
            return;
        }

        using var socket = await context.WebSockets.AcceptWebSocketAsync();
        var session = new ClientSession
        {
            SessionId = Guid.NewGuid().ToString("N"),
            Identity = identity,
            ClientType = clientType,
            IpAddress = ipAddress,
            Socket = socket
        };

        sessionManager.AddSession(session);
        logger.LogInformation("Socket connected session={SessionId} identity={Identity} type={Type}", session.SessionId, identity, clientType);

        try
        {
            await ProcessLoopAsync(session, context.RequestAborted);
        }
        finally
        {
            ackDeliveryTracker.RemoveBySession(session.SessionId);
            sessionManager.RemoveSession(session.SessionId);
            logger.LogInformation("Socket disconnected session={SessionId}", session.SessionId);
        }
    }

    private async Task ProcessLoopAsync(ClientSession session, CancellationToken abortToken)
    {
        while (session.Socket.State == WebSocketState.Open && !abortToken.IsCancellationRequested)
        {
            string text;
            try
            {
                text = await ReceiveTextAsync(session.Socket, abortToken);
                sessionManager.TouchSession(session.SessionId);
            }
            catch (OperationCanceledException)
            {
                await SafeCloseAsync(session.Socket, "Idle timeout");
                return;
            }
            catch (InvalidDataException)
            {
                await SafeCloseAsync(session.Socket, "Message too large");
                return;
            }

            var inbound = DeserializeInbound(text);
            if (inbound is null)
            {
                await SendSystemAsync(session.Socket, "invalid_payload", "Payload is not valid json.");
                continue;
            }

            var type = inbound.Type.Trim().ToLowerInvariant();
            if (type == "ack")
            {
                if (!string.IsNullOrWhiteSpace(inbound.DeliveryId))
                {
                    ackDeliveryTracker.TryAck(inbound.DeliveryId);
                }

                continue;
            }

            if (type != "publish")
            {
                await SendSystemAsync(session.Socket, "invalid_type", "type must be publish/ack.");
                continue;
            }

            await ForwardMessageAsync(session, inbound);
        }
    }

    private async Task ForwardMessageAsync(ClientSession sender, InboundMessage inbound)
    {
        var target = string.IsNullOrWhiteSpace(inbound.Target) ? "peer" : inbound.Target!;
        var recipients = sessionManager.GetTargetSessions(sender.Identity, target, sender.ClientType, sender.SessionId);

        foreach (var recipient in recipients)
        {
            var deliveryId = Guid.NewGuid().ToString("N");
            var packet = new
            {
                type = "delivery",
                deliveryId,
                identity = sender.Identity,
                fromClientType = sender.ClientType == ClientType.MiniApp ? "miniapp" : "web",
                payload = inbound.Payload,
                sentAt = DateTimeOffset.UtcNow
            };

            var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(packet, JsonOptions));
            await recipient.Socket.SendAsync(bytes, WebSocketMessageType.Text, true, CancellationToken.None);

            if (inbound.RequireAck)
            {
                ackDeliveryTracker.Track(new PendingDelivery
                {
                    DeliveryId = deliveryId,
                    RecipientSessionId = recipient.SessionId,
                    MessageBytes = bytes,
                    RetryCount = 0,
                    NextRetryUtc = DateTimeOffset.UtcNow.AddSeconds(_options.Ack.RetryIntervalSeconds)
                });
            }
        }
    }

    private async Task<string> ReceiveTextAsync(WebSocket socket, CancellationToken abortToken)
    {
        var buffer = new byte[4 * 1024];
        var total = 0;
        using var stream = new MemoryStream();

        while (true)
        {
            using var idleCts = CancellationTokenSource.CreateLinkedTokenSource(abortToken);
            idleCts.CancelAfter(TimeSpan.FromSeconds(_options.IdleTimeoutSeconds));

            var result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), idleCts.Token);
            if (result.MessageType == WebSocketMessageType.Close)
            {
                throw new OperationCanceledException();
            }

            total += result.Count;
            if (total > _options.MaxMessageBytes)
            {
                throw new InvalidDataException();
            }

            stream.Write(buffer, 0, result.Count);
            if (result.EndOfMessage)
            {
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }
    }

    private static InboundMessage? DeserializeInbound(string text)
    {
        try
        {
            return JsonSerializer.Deserialize<InboundMessage>(text, JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    private static async Task SendSystemAsync(WebSocket socket, string code, string message)
    {
        if (socket.State != WebSocketState.Open)
        {
            return;
        }

        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { type = "system", code, message }));
        await socket.SendAsync(bytes, WebSocketMessageType.Text, true, CancellationToken.None);
    }

    private static async Task SafeCloseAsync(WebSocket socket, string reason)
    {
        if (socket.State != WebSocketState.Open)
        {
            return;
        }

        await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, reason, CancellationToken.None);
    }
}
