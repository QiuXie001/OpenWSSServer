
using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;

namespace WssServer
{
    public class Program
    {
        private static readonly ConcurrentDictionary<string, WebSocket> Clients = new();

        public static async Task Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);
            var app = builder.Build();

            app.UseHttpsRedirection();
            app.UseWebSockets();

            app.Map("/ws", async context =>
            {
                if (!context.WebSockets.IsWebSocketRequest)
                {
                    context.Response.StatusCode = StatusCodes.Status400BadRequest;
                    await context.Response.WriteAsync("WebSocket request expected.");
                    return;
                }

                using var socket = await context.WebSockets.AcceptWebSocketAsync();
                var clientId = Guid.NewGuid().ToString("N");
                Clients[clientId] = socket;

                await BroadcastAsync($"{clientId} joined.");
                await ReceiveAndBroadcastAsync(clientId, socket);
                Clients.TryRemove(clientId, out _);
                await BroadcastAsync($"{clientId} left.");
            });

            app.MapGet("/", () => Results.Ok("WSS server is running. Connect to /ws with wss://"));

            await app.RunAsync();
        }

        private static async Task ReceiveAndBroadcastAsync(string clientId, WebSocket socket)
        {
            var buffer = new byte[4 * 1024];

            while (socket.State == WebSocketState.Open)
            {
                var result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), CancellationToken.None);

                if (result.MessageType == WebSocketMessageType.Close)
                {
                    await socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "Closed by client", CancellationToken.None);
                    return;
                }

                var message = await ReadMessageAsync(socket, result, buffer);
                await BroadcastAsync($"{clientId}: {message}");
            }
        }

        private static async Task<string> ReadMessageAsync(WebSocket socket, WebSocketReceiveResult firstResult, byte[] buffer)
        {
            using var messageStream = new MemoryStream();
            messageStream.Write(buffer, 0, firstResult.Count);

            var result = firstResult;
            while (!result.EndOfMessage)
            {
                result = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), CancellationToken.None);
                messageStream.Write(buffer, 0, result.Count);
            }

            return Encoding.UTF8.GetString(messageStream.ToArray());
        }

        private static async Task BroadcastAsync(string message)
        {
            var bytes = Encoding.UTF8.GetBytes(message);
            var segment = new ArraySegment<byte>(bytes);

            foreach (var client in Clients.Values)
            {
                if (client.State != WebSocketState.Open)
                {
                    continue;
                }

                await client.SendAsync(segment, WebSocketMessageType.Text, endOfMessage: true, CancellationToken.None);
            }
        }
    }
}
