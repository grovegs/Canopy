#if UNITY_EDITOR_OSX
using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

/// <summary>Streams the Game view through CanopySurface.dylib and feeds pointer messages back as a virtual mouse.</summary>
public sealed class CanopyStream : MonoBehaviour
{
    public const string SocketPath = "/tmp/canopy-gameview.sock";
    private const string Library = "CanopySurface";

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public uint Kind, A;
        public ulong B;
        public float C, D;
        public uint E, F;
    }

    [DllImport(Library)] private static extern void CanopySurface_SetSource(IntPtr texture);
    [DllImport(Library)] private static extern void CanopySurface_SetSocket(int fd);
    [DllImport(Library)] private static extern void CanopySurface_Release(int slot);
    [DllImport(Library)] private static extern void CanopySurface_KeepAwake(int on);
    [DllImport(Library)] private static extern void CanopySurface_Stats(out ulong frames, out ulong skipped);
    [DllImport(Library)] private static extern IntPtr CanopySurface_RenderEvent();

    private readonly ConcurrentQueue<Message> _pointer = new();
    private RenderTexture _target;
    private Mouse _mouse;
    private MouseState _state;
    private Thread _thread;
    private Socket _socket;
    private volatile bool _running;
    private volatile bool _benchmark;
    private volatile bool _quit;
    private bool _streaming = true;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        var go = new GameObject("Canopy Stream") { hideFlags = HideFlags.DontSave };
        DontDestroyOnLoad(go);
        go.AddComponent<CanopyStream>();
    }

    private void OnEnable()
    {
        Debug.Log($"CANOPY stream enabled {Screen.width}x{Screen.height}");
        Application.runInBackground = true;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = 60;
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        CanopySurface_KeepAwake(1);
        _mouse = InputSystem.AddDevice<Mouse>("CanopyMouse");
        InputSystem.onBeforeUpdate += PumpPointer;
        _running = true;
        _thread = new Thread(Connect) { IsBackground = true, Name = "Canopy" };
        _thread.Start();
        StartCoroutine(Capture());
        StartCoroutine(Benchmark());
    }

    // Leaving Play mode first keeps Unity from asking about scene backups at the next start.
    private void Update()
    {
        if (!_quit)
        {
            return;
        }

        _quit = false;
        UnityEditor.EditorApplication.playModeStateChanged += static state =>
        {
            if (state == UnityEditor.PlayModeStateChange.EnteredEditMode)
            {
                UnityEditor.EditorApplication.Exit(0);
            }
        };
        UnityEditor.EditorApplication.ExitPlaymode();
    }

    private void OnDisable()
    {
        _running = false;
        InputSystem.onBeforeUpdate -= PumpPointer;
        CanopySurface_SetSocket(-1);
        _socket?.Dispose();
        CanopySurface_SetSource(IntPtr.Zero);
        CanopySurface_KeepAwake(0);
        InputSystem.RemoveDevice(_mouse);
        if (_target != null)
        {
            _target.Release();
        }
    }

    private void Connect()
    {
        string last = null;
        while (_running)
        {
            try
            {
                using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                socket.Connect(new UnixDomainSocketEndPoint(SocketPath));
                _socket = socket;
                Debug.Log("CANOPY connected");
                CanopySurface_SetSocket((int)socket.Handle);
                var buffer = new byte[Marshal.SizeOf<Message>()];
                while (_running)
                {
                    for (var read = 0; read < buffer.Length;)
                    {
                        var count = socket.Receive(buffer, read, buffer.Length - read, SocketFlags.None);
                        if (count == 0)
                        {
                            throw new IOException("closed");
                        }

                        read += count;
                    }

                    var message = MemoryMarshal.Read<Message>(buffer);
                    switch (message.Kind)
                    {
                        case 10: _pointer.Enqueue(message); break;
                        case 11: CanopySurface_Release((int)message.A); break;
                        case 12: _benchmark = true; break;
                        case 13: _quit = true; break;
                    }
                }
            }
            catch (Exception exception)
            {
                if (_running && exception.Message != last)
                {
                    last = exception.Message;
                    Debug.LogWarning($"Canopy link: {exception.Message}");
                }

                CanopySurface_SetSocket(-1);
                Thread.Sleep(500);
            }
        }
    }

    // Runs before the input update, so a click is seen by this very frame.
    private void PumpPointer()
    {
        // Not Screen.width/height: during the input update they describe whichever Editor window is current.
        while (_target != null && _pointer.TryDequeue(out var message))
        {
            _state.position = new Vector2(message.C * _target.width, (1 - message.D) * _target.height);
            if (message.A == 1)
            {
                _state = _state.WithButton(MouseButton.Left);
            }
            else if (message.A == 2)
            {
                _state = _state.WithButton(MouseButton.Left, false);
            }

            InputSystem.QueueStateEvent(_mouse, _state);
        }
    }

    private IEnumerator Capture()
    {
        // Batch mode has no Game view and never reaches end of frame. It only streams a test pattern, to exercise the plugin.
        var end = Application.isBatchMode ? null : new WaitForEndOfFrame();
        while (true)
        {
            yield return end;
            if (!_streaming)
            {
                continue;
            }

            if (_target == null || _target.width != Screen.width || _target.height != Screen.height)
            {
                var old = _target;
                _target = new RenderTexture(Screen.width, Screen.height, 0, RenderTextureFormat.BGRA32) { name = "Canopy" };
                _target.Create();
                CanopySurface_SetSource(_target.GetNativeTexturePtr());
                if (old != null)
                {
                    old.Release();
                }
            }

            if (Application.isBatchMode)
            {
                var previous = RenderTexture.active;
                RenderTexture.active = _target;
                GL.Clear(true, true, Color.HSVToRGB(Time.time * 0.2f % 1, 1, 1));
                RenderTexture.active = previous;
            }
            else
            {
                ScreenCapture.CaptureScreenshotIntoRenderTexture(_target);
            }

            GL.IssuePluginEvent(CanopySurface_RenderEvent(), 0);
        }
    }

    // Alternates off/on so drift (heat, other apps) hits both sides equally.
    private IEnumerator Benchmark()
    {
        while (!_benchmark)
        {
            yield return null;
        }

        Application.targetFrameRate = -1;
        var off = new List<float>();
        var on = new List<float>();
        for (var block = 0; block < 20; block++)
        {
            _streaming = block % 2 == 1;
            var samples = _streaming ? on : off;
            var until = Time.realtimeSinceStartup + 0.5f;
            while (Time.realtimeSinceStartup < until)
            {
                yield return null;
            }

            until += 1.5f;
            while (Time.realtimeSinceStartup < until)
            {
                yield return null;
                samples.Add(Time.unscaledDeltaTime * 1000);
            }
        }

        _streaming = true;
        Application.targetFrameRate = 60;
        CanopySurface_Stats(out var frames, out var skipped);
        File.WriteAllText("/tmp/canopy-bench.txt",
            $"{Screen.width}x{Screen.height}\noff {Describe(off)}\non  {Describe(on)}\nshared {frames} skipped {skipped}\n");
    }

    private static string Describe(List<float> samples)
    {
        samples.Sort();
        var sum = 0f;
        foreach (var sample in samples)
        {
            sum += sample;
        }

        return FormattableString.Invariant(
            $"n={samples.Count} mean={sum / samples.Count:0.000} p50={samples[samples.Count / 2]:0.000} p95={samples[samples.Count * 95 / 100]:0.000} ms");
    }
}
#endif
