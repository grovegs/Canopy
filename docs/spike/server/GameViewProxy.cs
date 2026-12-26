using System.Net.WebSockets;
using Microsoft.Extensions.Options;

namespace GroveGames.RemoteDev.Relay;

/// <summary>
/// Minimal reverse proxy to Unity's Render Streaming WebApp (receiver page + signaling).
/// Serving it from the same origin as /relay means one Cloudflare hostname, one Access login,
/// and no third-party-cookie problems for the Game View iframe on iOS.
/// </summary>
public sealed class GameViewProxy(IOptions<RelayOptions> options, ILogger<GameViewProxy> logger)
{
    private static readonly HashSet<string> HopByHop = new(StringComparer.OrdinalIgnoreCase)
    {
        "Connection", "Keep-Alive", "Proxy-Connection", "Transfer-Encoding", "Upgrade", "TE", "Trailer", "Host",
    };

    private readonly HttpClient _http = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        AutomaticDecompression = System.Net.DecompressionMethods.None,
    })
    {
        Timeout = Timeout.InfiniteTimeSpan,
    };

    private Uri Upstream => new(options.Value.GameViewUpstream);

    public Task HandleAsync(HttpContext context) =>
        context.WebSockets.IsWebSocketRequest ? BridgeWebSocketAsync(context) : ForwardHttpAsync(context);

    private async Task ForwardHttpAsync(HttpContext context)
    {
        var request = context.Request;
        var target = new Uri(Upstream, request.Path.Value + request.QueryString.Value);

        using var message = new HttpRequestMessage(new HttpMethod(request.Method), target);
        if (request.ContentLength > 0 || request.Headers.TransferEncoding.Count > 0)
        {
            message.Content = new StreamContent(request.Body);
        }

        foreach (var (name, value) in request.Headers)
        {
            if (HopByHop.Contains(name))
            {
                continue;
            }
            if (!message.Headers.TryAddWithoutValidation(name, value.ToArray()))
            {
                message.Content?.Headers.TryAddWithoutValidation(name, value.ToArray());
            }
        }

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, context.RequestAborted);
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning("Game view upstream unreachable: {Message}", ex.Message);
            context.Response.StatusCode = StatusCodes.Status502BadGateway;
            await context.Response.WriteAsync("Render Streaming WebApp is not running.", context.RequestAborted);
            return;
        }

        using (response)
        {
            context.Response.StatusCode = (int)response.StatusCode;
            foreach (var (name, values) in response.Headers.Concat(response.Content.Headers))
            {
                if (!HopByHop.Contains(name))
                {
                    context.Response.Headers[name] = values.ToArray();
                }
            }
            await response.Content.CopyToAsync(context.Response.Body, context.RequestAborted);
        }
    }

    private async Task BridgeWebSocketAsync(HttpContext context)
    {
        var builder = new UriBuilder(Upstream)
        {
            Scheme = Upstream.Scheme == Uri.UriSchemeHttps ? "wss" : "ws",
            Path = context.Request.Path.Value,
            Query = context.Request.QueryString.Value?.TrimStart('?'),
        };

        using var upstream = new ClientWebSocket();
        foreach (var protocol in context.WebSockets.WebSocketRequestedProtocols)
        {
            upstream.Options.AddSubProtocol(protocol);
        }

        try
        {
            await upstream.ConnectAsync(builder.Uri, context.RequestAborted);
        }
        catch (WebSocketException ex)
        {
            logger.LogWarning("Signaling upstream unreachable: {Message}", ex.Message);
            context.Response.StatusCode = StatusCodes.Status502BadGateway;
            return;
        }

        using var downstream = await context.WebSockets.AcceptWebSocketAsync(upstream.SubProtocol);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);

        var toUpstream = PumpAsync(downstream, upstream, cts.Token);
        var toDownstream = PumpAsync(upstream, downstream, cts.Token);
        await Task.WhenAny(toUpstream, toDownstream);
        await cts.CancelAsync();
    }

    private static async Task PumpAsync(WebSocket from, WebSocket to, CancellationToken cancellationToken)
    {
        var buffer = new byte[16 * 1024];
        try
        {
            while (from.State == WebSocketState.Open && to.State == WebSocketState.Open)
            {
                var result = await from.ReceiveAsync(buffer, cancellationToken);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    await to.CloseOutputAsync(
                        from.CloseStatus ?? WebSocketCloseStatus.NormalClosure,
                        from.CloseStatusDescription,
                        CancellationToken.None);
                    return;
                }
                await to.SendAsync(buffer.AsMemory(0, result.Count), result.MessageType, result.EndOfMessage, cancellationToken);
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or WebSocketException)
        {
            // One side closed.
        }
    }
}
