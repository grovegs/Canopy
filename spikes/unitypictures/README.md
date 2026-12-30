# Spike 4: Unity's picture without macOS

**Result: passed on macOS only (2026-12-30).** The Unity package can send the shared picture format (NV12, `docs/design.md`) without a native plugin: a compute shader turns the Game view into NV12, `AsyncGPUReadback` brings it to memory, and a thread sends it over a socket. **Nothing here ran on Windows or Linux.**

Throwaway code. Do not reference it from `src/`.

## Measured

Apple M2 Pro, macOS 15.4.1, Unity 6000.7.0f1 with URP, Metal, the sample project, the Editor hidden and the screen of the Mac locked. One run of 6 seconds each.

| Size      | Pictures | Game frames/s | Sent/s | Main thread per frame | Picture is late by | Processor |
| --------- | -------- | ------------- | ------ | --------------------- | ------------------ | --------- |
| 1600×1200 | Off      | 59.3          |        |                       |                    | 65 %      |
| 1600×1200 | On       | 58.1          | 57.6   | 0.02 ms               | 31 ms              | 79 %      |
| 1178×2556 | Off      | 59.3          |        |                       |                    | 61 %      |
| 1178×2556 | On       | 58.0          | 57.5   | 0.02 ms               | 31 ms              | 82 %      |

- Main thread is the time to ask for a picture. What the GPU needs for it was not measured.
- Late is the time from asking for a picture to having it in memory, about two frames. The shared surface on macOS has no such step, so macOS stays with it.
- The processor is Unity's alone, where 100 % is one core. The receiver only counted the pictures.
- No allocation per frame.

## What went wrong first

1. **10 frames a second, also without pictures.** The screen was locked, and Unity then wakes itself only 10 times a second. `EditorApplication.SignalTick` on every update brings 60 back. `EditorApplication.QueuePlayerLoopUpdate` does not.
2. **The picture was upside down.** On Metal the first row of the captured texture is the top one. The code turns it only where `SystemInfo.graphicsUVStartsAtTop` is false, which was not tried.

## Still open for Windows and Linux

- Whether the Editor can stay out of sight there while it still draws.
- Direct3D 11 and 12, Vulkan and OpenGL: the direction of the picture, compute shaders and the speed of the readback.
- How the Editor's dialogs become questions in the tab without the native plugin.
- The way back for input. `CanopyLink` uses a Unix socket, `ProjectKey` calls `realpath` from libc.

## Run it

Copy `Unity/` into the `Assets` of a copy of `sandbox/UnityApplication`, put `-unsafe` into its `csc.rsp` and take `-nullable:enable` out, then:

```bash
./measure.sh /Applications/Unity/Hub/Editor/6000.7.0f1/Unity.app/Contents/MacOS/Unity <project> <output folder>
python3 toimage.py <output folder>/1600x1200.nv12 picture.ppm
```
