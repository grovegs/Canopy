using System.Buffers.Binary;
using System.Diagnostics;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

// Server and client run in this one process, so both use the same clock. The client goes out to Cloudflare and back.
// Usage: Tunnel PATH_TO_CLOUDFLARED [HOLD_SECONDS]
const int Port = 5199;
var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
var hold = args.Length > 1 ? int.Parse(args[1]) : 0;

var server = await StartServerAsync();
await MeasureAsync("local 30 FPS, 60 KB", new Uri($"ws://127.0.0.1:{Port}/"), 30, 60_000, 5);

var start = Stopwatch.StartNew();
using var tunnel = Process.Start(new ProcessStartInfo(args[0], ["tunnel", "--no-autoupdate", "--url", $"http://127.0.0.1:{Port}"]) { RedirectStandardError = true })!;

try
{
    var address = await ReadAddressAsync(tunnel);
    Console.WriteLine($"address given after {start.Elapsed.TotalSeconds:F1} s");
    await WaitUntilReachableAsync(address);
    Console.WriteLine($"reachable after {start.Elapsed.TotalSeconds:F1} s");
    Console.WriteLine($"without the token: {await TryAsync(address, "wrong")}");

    var holding = hold > 0 ? HoldAsync(address, hold) : Task.CompletedTask;
    await MeasureAsync("tunnel chat only", address, 0, 0, 5);
    await MeasureAsync("tunnel 30 FPS, 30 KB", address, 30, 30_000, 8);
    await MeasureAsync("tunnel 30 FPS, 60 KB", address, 30, 60_000, 8);
    await MeasureAsync("tunnel 60 FPS, 60 KB", address, 60, 60_000, 8);
    await holding;

    await server.StopAsync();
    await server.DisposeAsync();
    server = await StartServerAsync();
    Console.WriteLine($"same address after the server restarted: {await TryAsync(address, token)}");
}
finally
{
    tunnel.Kill();
    await server.StopAsync();
}

async Task<WebApplication> StartServerAsync()
{
    var builder = WebApplication.CreateSlimBuilder();
    builder.Logging.ClearProviders();
    builder.WebHost.ConfigureKestrel(options => options.ListenLocalhost(Port));
    var app = builder.Build();
    app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(20) });
    app.Run(async context =>
    {
        var sent = context.Request.Headers.Authorization.ToString();

        if (!CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(sent), System.Text.Encoding.UTF8.GetBytes(token)))
        {
            context.Response.StatusCode = 401;
            return;
        }

        var fps = int.Parse(context.Request.Query["fps"].ToString());
        var size = int.Parse(context.Request.Query["size"].ToString());
        using var socket = await context.WebSockets.AcceptWebSocketAsync();
        await ServeAsync(socket, fps, size);
    });
    await app.StartAsync();
    return app;
}

// One byte of kind, eight of time. Pings come straight back, between the frames.
static async Task ServeAsync(WebSocket socket, int fps, int size)
{
    using var gate = new SemaphoreSlim(1);
    using var stop = new CancellationTokenSource();
    var frames = fps == 0 ? Task.CompletedTask : SendFramesAsync();
    var buffer = new byte[64];

    try
    {
        while (true)
        {
            var result = await socket.ReceiveAsync(buffer.AsMemory(), CancellationToken.None);

            if (result.MessageType == WebSocketMessageType.Close)
            {
                break;
            }

            await gate.WaitAsync();
            await socket.SendAsync(buffer.AsMemory(0, result.Count), WebSocketMessageType.Binary, true, CancellationToken.None);
            gate.Release();
        }
    }
    catch (WebSocketException)
    {
    }

    stop.Cancel();
    await frames;

    if (socket.State == WebSocketState.CloseReceived)
    {
        await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, CancellationToken.None);
    }

    async Task SendFramesAsync()
    {
        var frame = RandomNumberGenerator.GetBytes(size);
        frame[0] = 1;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1.0 / fps));

        try
        {
            while (await timer.WaitForNextTickAsync(stop.Token))
            {
                await gate.WaitAsync(stop.Token);

                try
                {
                    BinaryPrimitives.WriteInt64LittleEndian(frame.AsSpan(1), Stopwatch.GetTimestamp());
                    await socket.SendAsync(frame.AsMemory(), WebSocketMessageType.Binary, true, CancellationToken.None);
                }
                finally
                {
                    gate.Release();
                }
            }
        }
        catch (Exception exception) when (exception is OperationCanceledException or WebSocketException)
        {
        }
    }
}

async Task<ClientWebSocket> ConnectAsync(Uri address, string sent, int fps, int size)
{
    var socket = new ClientWebSocket();
    socket.Options.SetRequestHeader("Authorization", sent);
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
    await socket.ConnectAsync(new Uri(address, $"?fps={fps}&size={size}"), timeout.Token);
    return socket;
}

async Task<string> TryAsync(Uri address, string sent)
{
    try
    {
        using var socket = await ConnectAsync(address, sent, 0, 0);
        return "connected";
    }
    catch (Exception exception) when (exception is WebSocketException or OperationCanceledException)
    {
        return exception.Message;
    }
}

async Task MeasureAsync(string name, Uri address, int fps, int size, int seconds)
{
    using var socket = await ConnectAsync(address, token, fps, size);
    using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
    var frames = new List<double>();
    var pings = new List<double>();
    var gaps = new List<double>();
    var last = 0L;
    var pinging = PingAsync(socket, stop.Token);
    var buffer = new byte[Math.Max(size, 64)];

    try
    {
        while (true)
        {
            var count = 0;
            ValueWebSocketReceiveResult result;

            do
            {
                result = await socket.ReceiveAsync(buffer.AsMemory(count), stop.Token);
                count += result.Count;
            }
            while (!result.EndOfMessage);

            var elapsed = Stopwatch.GetElapsedTime(BinaryPrimitives.ReadInt64LittleEndian(buffer.AsSpan(1))).TotalMilliseconds;

            if (buffer[0] == 0)
            {
                pings.Add(elapsed);
                continue;
            }

            frames.Add(elapsed);

            if (last != 0)
            {
                gaps.Add(Stopwatch.GetElapsedTime(last).TotalMilliseconds);
            }

            last = Stopwatch.GetTimestamp();
        }
    }
    catch (OperationCanceledException)
    {
    }

    await pinging;
    var video = fps == 0 ? "" : $"{frames.Count / (double)seconds:F1} FPS, frame {Describe(frames)}, longest gap {gaps.Max():F0} ms, ";
    Console.WriteLine($"{name}: {video}round trip {Describe(pings)}");
}

static async Task PingAsync(WebSocket socket, CancellationToken cancellationToken)
{
    var message = new byte[24];

    try
    {
        while (true)
        {
            BinaryPrimitives.WriteInt64LittleEndian(message.AsSpan(1), Stopwatch.GetTimestamp());
            await socket.SendAsync(message.AsMemory(), WebSocketMessageType.Binary, true, cancellationToken);
            await Task.Delay(50, cancellationToken);
        }
    }
    catch (Exception exception) when (exception is OperationCanceledException or WebSocketException)
    {
    }
}

// Cloudflare closes idle connections, so this one stays silent except for WebSocket keep-alives.
async Task HoldAsync(Uri address, int seconds)
{
    using var socket = await ConnectAsync(address, token, 0, 0);
    var watch = Stopwatch.StartNew();
    using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));

    try
    {
        await socket.ReceiveAsync(new byte[64].AsMemory(), stop.Token);
        Console.WriteLine($"idle connection closed after {watch.Elapsed.TotalSeconds:F0} s");
    }
    catch (OperationCanceledException)
    {
        Console.WriteLine($"idle connection still open after {seconds} s");
    }
    catch (WebSocketException exception)
    {
        Console.WriteLine($"idle connection failed after {watch.Elapsed.TotalSeconds:F0} s: {exception.Message}");
    }
}

static async Task<Uri> ReadAddressAsync(Process tunnel)
{
    var found = new TaskCompletionSource<Uri>();
    tunnel.ErrorDataReceived += (_, e) =>
    {
        if (e.Data is null)
        {
            found.TrySetException(new InvalidOperationException("cloudflared ended."));
            return;
        }

        if (e.Data.Contains(" ERR ") || e.Data.Contains("Registered tunnel connection"))
        {
            Console.WriteLine(Regex.Replace(e.Data, @"\d+\.\d+\.\d+\.\d+", "<ip>"));
        }

        if (Regex.Match(e.Data, @"https://([a-z0-9-]+\.trycloudflare\.com)") is { Success: true } match && !match.Value.Contains("//api."))
        {
            found.TrySetResult(new Uri($"wss://{match.Groups[1].Value}/"));
        }
    };
    tunnel.BeginErrorReadLine();
    return await found.Task.WaitAsync(TimeSpan.FromSeconds(30));
}

async Task WaitUntilReachableAsync(Uri address)
{
    // A name looked up too early is remembered as missing, so wait before the first try.
    await Task.Delay(4000);

    for (var attempt = 0; attempt < 15; attempt++)
    {
        var result = await TryAsync(address, token);

        if (result == "connected")
        {
            return;
        }

        Console.WriteLine($"not yet: {result}");
        await Task.Delay(2000);
    }

    throw new InvalidOperationException("The tunnel never became reachable.");
}

static string Describe(List<double> values)
{
    values.Sort();
    return values.Count == 0 ? "none" : $"median {values[values.Count / 2]:F0} ms, p95 {values[(int)(values.Count * 0.95)]:F0} ms, worst {values[^1]:F0} ms";
}
