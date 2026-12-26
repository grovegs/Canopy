# Spike 3: tunnel

**Result: works at 30 FPS (2026-12-26).** `cloudflared` 2026.12.2 reaches a WebSocket on this Mac from the internet with no account, no open port and nothing to host. Tried with .NET 11, Kestrel and `ClientWebSocket`, published with Native AOT without warnings.

Throwaway code. Do not reference it from `src/`.

## Run

Get `cloudflared` from [its releases](https://github.com/cloudflare/cloudflared/releases), then:

```bash
dotnet run -c Release --project spikes/tunnel/App -- /path/to/cloudflared 130
```

It opens a temporary public address, sends random bytes shaped like JPEG frames, and closes the address when it ends. The last number is how long to hold a silent connection, and can be left out.

## Results

Server and client ran on the same Mac in one process, so they share a clock. Everything went to Cloudflare in Frankfurt and back over the same home connection, which measured 27 Mbit/s up and 98 down.

| Case                  | Frames per second | Frame age, median / p95 | Round trip of a 24-byte message, median / p95 |
| --------------------- | ----------------- | ----------------------- | --------------------------------------------- |
| Local, 30 FPS, 60 KB  | 30.2              | 0 / 0 ms                | 0 / 1 ms                                      |
| Tunnel, no video      |                   |                         | 92 / 98 ms                                    |
| Tunnel, 30 FPS, 30 KB | 30.4              | 61 / 65 ms              | 99 / 113 ms                                   |
| Tunnel, 30 FPS, 60 KB | 30.2              | 73 / 81 ms              | 112 / 129 ms                                  |
| Tunnel, 60 FPS, 60 KB | 34.2              | 914 / 1066 ms           | 995 / 1140 ms                                 |

- The address arrives 4.4 s after starting, and answered at the first try 4.5 s later.
- A connection without the token gets 401 and never becomes a WebSocket.
- The address keeps working when the server behind it restarts, as long as `cloudflared` runs.
- A connection with nothing but WebSocket keep-alives every 20 s was still open after 130 s.
- A second run gave the same numbers, except 35.2 FPS and a median frame age of 521 ms in the last case.

## What it means for Canopy

1. **Send only what the connection carries.** It stopped at about 16 Mbit/s here, and then everything waits behind a second of queued frames, the chat too. Canopy must skip frames when the last one has not left yet. Whether the home connection or the tunnel set that limit is not known.
2. **Keep `cloudflared` running while Canopy restarts**, so a paired phone finds the same address.
3. **Encrypt inside the connection.** Cloudflare ends TLS, so it could read what passes.
4. **Treat it as replaceable.** Cloudflare offers these addresses for testing and development, promises no uptime and may stop them.

## Not tried

A phone, a mobile network, real JPEG frames from a game, encryption inside the connection, Windows, and hours of use.
