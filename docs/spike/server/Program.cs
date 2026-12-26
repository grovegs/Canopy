using System.Net.WebSockets;
using System.Text.Json;
using GroveGames.RemoteDev.Relay;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateSlimBuilder(args);

builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.TypeInfoResolverChain.Insert(0, RelayJson.Default));
builder.Services.Configure<RelayOptions>(builder.Configuration.GetSection(RelayOptions.SectionName));
builder.Services.AddSingleton<Broadcaster>();
builder.Services.AddSingleton<ClaudeSession>();
builder.Services.AddSingleton<UnityControl>();
builder.Services.AddSingleton<GameViewProxy>();

var app = builder.Build();

var relayOptions = app.Services.GetRequiredService<IOptions<RelayOptions>>().Value;
if (!Directory.Exists(relayOptions.UnityProjectPath))
{
    throw new InvalidOperationException($"Relay:UnityProjectPath '{relayOptions.UnityProjectPath}' does not exist. Set it in appsettings.json.");
}

// Cloudflare closes idle WebSockets after ~100 s; ping well inside that.
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(30) });

// Reject cross-site WebSocket handshakes (another page abusing your Access session).
app.Use(async (context, next) =>
{
    if (context.WebSockets.IsWebSocketRequest
        && context.Request.Headers.Origin is { Count: > 0 } origin
        && Uri.TryCreate(origin.ToString(), UriKind.Absolute, out var originUri)
        && !string.Equals(originUri.Authority, context.Request.Host.Value, StringComparison.OrdinalIgnoreCase))
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return;
    }
    await next(context);
});

app.UseDefaultFiles();
app.UseStaticFiles();

var proxy = app.Services.GetRequiredService<GameViewProxy>();

// "/" is the relay page for browsers, but Render Streaming signaling also connects to "/" as a WebSocket.
app.Map("/", (RequestDelegate)(context =>
{
    if (context.WebSockets.IsWebSocketRequest)
    {
        return proxy.HandleAsync(context);
    }
    context.Response.Redirect("/relay/");
    return Task.CompletedTask;
}));

app.MapGet("/relay/config", (IOptions<RelayOptions> options, UnityControl unity) =>
    new ClientConfig(options.Value.GameViewPath, [.. unity.Actions]));

app.Map("/relay/ws", (RequestDelegate)HandleRelaySocketAsync);

// Everything else (receiver page, its scripts, signaling) goes to the Render Streaming WebApp.
// "{**path}" instead of the default fallback, which skips paths with file extensions like /js/main.js.
app.MapFallback("{**path}", (RequestDelegate)proxy.HandleAsync);

app.Run();

static async Task HandleRelaySocketAsync(HttpContext context)
{
    if (!context.WebSockets.IsWebSocketRequest)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        return;
    }

    var services = context.RequestServices;
    var hub = services.GetRequiredService<Broadcaster>();
    var claude = services.GetRequiredService<ClaudeSession>();
    var unity = services.GetRequiredService<UnityControl>();
    var logger = services.GetRequiredService<ILogger<Program>>();

    using var socket = await context.WebSockets.AcceptWebSocketAsync();
    var client = hub.Add(socket);
    client.TryEnqueue(Events.Status(claude.IsRunning, sessionId: null));

    var buffer = new byte[64 * 1024];
    try
    {
        while (socket.State == WebSocketState.Open)
        {
            var length = 0;
            ValueWebSocketReceiveResult result;
            do
            {
                if (length == buffer.Length)
                {
                    await socket.CloseAsync(WebSocketCloseStatus.MessageTooBig, "Message too big", CancellationToken.None);
                    return;
                }
                result = await socket.ReceiveAsync(buffer.AsMemory(length), context.RequestAborted);
                length += result.Count;
            }
            while (!result.EndOfMessage && result.MessageType != WebSocketMessageType.Close);

            if (result.MessageType == WebSocketMessageType.Close)
            {
                await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
                return;
            }

            ClientMessage? message;
            try
            {
                message = JsonSerializer.Deserialize(buffer.AsSpan(0, length), RelayJson.Default.ClientMessage);
            }
            catch (JsonException)
            {
                continue;
            }

            switch (message)
            {
                case { Type: "chat", Text: { Length: > 0 } text }:
                    await claude.SendAsync(text, context.RequestAborted);
                    break;
                case { Type: "unity", Action: { Length: > 0 } action }:
                    // Fire and forget: a slow recompile must not block the chat on this connection.
                    _ = unity.RunAsync(action, CancellationToken.None);
                    break;
                case { Type: "interrupt" }:
                    await claude.InterruptAsync();
                    break;
            }
        }
    }
    catch (Exception ex) when (ex is WebSocketException or OperationCanceledException)
    {
        // Phone disconnected.
    }
    catch (Exception ex)
    {
        logger.LogError(ex, "Relay socket failed");
    }
    finally
    {
        hub.Remove(client);
        await client.SendLoop;
    }
}
