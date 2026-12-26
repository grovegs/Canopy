# Remote Dev

Develop a Unity game from your phone: live Game View on top, Claude Code chat below, Play/Stop buttons in the header. One page, one hostname, one login.

```
Phone (PWA) ──HTTPS/WSS──▶ Cloudflare Tunnel + Access ──▶ relay (127.0.0.1:5080, .NET Native AOT)
                                                            ├─ /relay/ws  → claude -p (stream-json) in the Unity project
                                                            ├─ buttons    → unity CLI (play / stop / recompile)
                                                            └─ /*         → Render Streaming WebApp (127.0.0.1:8080)
Phone ◀──────────── WebRTC video + touch input (direct, or via Cloudflare TURN) ────────────▶ Unity Editor
```

## Layout

| Path | What |
|---|---|
| `server/` | ASP.NET Core minimal API, Native AOT, plain WebSocket |
| `server/wwwroot/relay/` | The phone page (installable PWA) |
| `unity/Assets/RemoteDev/Editor/` | Spawns the streaming rig on every Play Mode |
| `cloudflared/config.yml` | Tunnel config |

## Setup

### 1. Unity

1. Install the Pipeline package so the Unity CLI can drive the Editor: `unity pipeline install --project-path <project>`.
2. Add `com.unity.renderstreaming` to the project.
3. Copy `unity/Assets/RemoteDev` into the project.
4. Make a prefab at `Assets/RemoteDev/RemoteStreaming.prefab` with:
   - `SignalingManager`: signaling URL `ws://127.0.0.1:8080` (WebSocket signaling).
   - `Broadcast` handler, with the two components below added to its stream list.
   - `VideoStreamSender`: **Source = Screen** (Camera misses Screen Space Overlay UI), 720p, 30 fps.
   - `InputReceiver`: so taps on the phone reach the game.
5. Set the Game View to a phone resolution (e.g. 1080×1920). The stream follows its size.
6. Preferences > General > **Interaction Mode: No Throttling**. Otherwise an unfocused Editor drops to a few fps and the stream looks frozen.

`Tools > Remote Dev > Stream Play Mode` turns streaming on/off for this machine.

### 2. Render Streaming WebApp

Download the WebApp for your OS from the Render Streaming releases page and run it on port 8080 (check `webserver --help` for the port and WebSocket flags of your version). Open `http://127.0.0.1:8080/receiver/index.html` on the PC and press Play in Unity to confirm the stream works locally before going further.

### 3. Relay

Edit `server/appsettings.json`:
- `UnityProjectPath`: your project folder.
- `ClaudePath`: `claude.cmd` if Claude Code came from npm on Windows.
- `ClaudeExtraArgs`: nobody is at the PC to approve tool prompts. Allowlist what you trust in the project's `.claude/settings.json` and pick a permission mode.
- `UnityActions`: verify the command names with `unity command --query playmode` and add more buttons (any `unity` arguments work).
- `GameViewPath`: the receiver page of your WebApp version.

```bash
cd server
dotnet run                                   # dev
dotnet publish -c Release -r win-x64         # single native exe in bin/Release/net10.0/win-x64/publish
```

Open `http://127.0.0.1:5080` on the PC to test.

### 4. Cloudflare

1. Fill in `cloudflared/config.yml` and run the tunnel.
2. **Zero Trust > Access > Applications**: protect `dev.example.com`, allow only your email. The page can drive Claude on your PC, so it must never be public.
3. **TURN for mobile data**: create TURN credentials under Cloudflare Realtime and add them as ICE servers in both places:
   - Unity: `SignalingManager` ICE servers.
   - WebApp: the receiver's RTC configuration (`config.js` in the WebApp client).
   Without TURN it usually works on Wi-Fi but not on cellular.

### 5. Phone

Open `https://dev.example.com`, log in once, then "Add to Home Screen". The ⇵ button cycles split / game-only / chat-only.

## Protocol

Phone → relay (`/relay/ws`):
```json
{"type":"chat","text":"make the raid timer 90 seconds"}
{"type":"unity","action":"play"}
{"type":"interrupt"}
```

Relay → phone: `claude` (raw stream-json event), `user`, `status`, `unity`, `log`. The last 500 events are replayed on reconnect, so locking the phone loses nothing.

## Notes

- Claude runs as one long-lived `claude -p --input-format stream-json --output-format stream-json --verbose` process. Stop kills it; the next message restarts it with `--resume <session-id>`, so context is kept.
- Kestrel binds to loopback only; the tunnel is the only way in. WebSocket handshakes from other origins are rejected.
- Not yet compiled; written for .NET 10. Expect small fixes on first build.
