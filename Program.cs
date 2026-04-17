using WssServer.Background;
using WssServer.Configuration;
using WssServer.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Services.Configure<WssServerOptions>(builder.Configuration.GetSection("Wss"));
builder.Services.AddSingleton<IConnectionAuthenticator, ConnectionAuthenticator>();
builder.Services.AddSingleton<ISessionManager, SessionManager>();
builder.Services.AddSingleton<IAckDeliveryTracker, AckDeliveryTracker>();
builder.Services.AddSingleton<WssGateway>();
builder.Services.AddHostedService<AckRetryWorker>();

var app = builder.Build();
var wssOptions = app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<WssServerOptions>>().Value;

app.UseHttpsRedirection();
app.UseWebSockets(new WebSocketOptions
{
    KeepAliveInterval = TimeSpan.FromSeconds(wssOptions.KeepAliveSeconds)
});

app.Map(wssOptions.RoutePath, async context =>
{
    var gateway = context.RequestServices.GetRequiredService<WssGateway>();
    await gateway.HandleAsync(context);
});

app.MapGet("/", () => Results.Ok(new
{
    name = "WssServer",
    wsPath = wssOptions.RoutePath,
    description = "Use wss://<host>" + wssOptions.RoutePath + " for realtime communication."
}));

await app.RunAsync();
