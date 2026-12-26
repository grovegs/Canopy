# Spike (reference only)

Throwaway prototype written before the design doc. It was never compiled. Do not build, edit or extend it; borrow ideas from it:

- `server/GameViewProxy.cs`: same-origin reverse proxy with WebSocket bridging
- `server/Program.cs`: WebSocket receive loop, origin check
- `server/ClaudeSession.cs`: `claude -p` stream-json process handling
- `server/wwwroot/relay/`: the phone page
- `unity/.../RemoteStreamingBootstrap.cs`: Play Mode rig spawning

The real implementation follows `docs/design.md`.
