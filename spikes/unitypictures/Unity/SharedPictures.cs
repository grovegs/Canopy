using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Rendering;

public sealed unsafe class SharedPictures : MonoBehaviour
{
    private const int SlotCount = 3;
    private const int HeaderSize = 20;
    private const uint Mark = 0x3231564E;

    private readonly NativeArray<uint>[] _slots = new NativeArray<uint>[SlotCount];
    private readonly GraphicsBuffer[] _buffers = new GraphicsBuffer[SlotCount];
    private readonly ConcurrentQueue<int> _free = new();
    private readonly BlockingCollection<int> _ready = new(SlotCount);
    private readonly byte[] _header = new byte[HeaderSize];
    private Socket _socket;
    private Thread _thread;
    private ComputeShader _shader;
    private RenderTexture _source;
    private int _stride;
    private int _frames;
    private int _updates;
    private int _sent;
    private int _busy;
    private int _failed;
    private int _waiting;
    private double _work;
    private double _latency;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        if (Environment.GetEnvironmentVariable("CANOPY_TRY_PORT") is { Length: > 0 })
        {
            DontDestroyOnLoad(new GameObject("Shared pictures", typeof(SharedPictures)));
        }
    }

    private IEnumerator Start()
    {
        Application.runInBackground = true;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = 60;
        var isOn = Environment.GetEnvironmentVariable("CANOPY_TRY_MODE") != "off";
        var seconds = double.Parse(Environment.GetEnvironmentVariable("CANOPY_TRY_SECONDS") ?? "8", CultureInfo.InvariantCulture);
#if UNITY_EDITOR_OSX
        CanopySurface_KeepAwake(1);
#endif
        yield return new WaitForSecondsRealtime(4);

        if (isOn)
        {
            Prepare();
        }

#if UNITY_EDITOR
        UnityEditor.EditorApplication.update += () => _updates++;
#endif
        var process = Process.GetCurrentProcess();
        var processor = process.TotalProcessorTime;
        var watch = Stopwatch.StartNew();
        var endOfFrame = new WaitForEndOfFrame();
        var memory = GC.GetAllocatedBytesForCurrentThread();

        while (watch.Elapsed.TotalSeconds < seconds)
        {
            yield return endOfFrame;
            _frames++;

            if (isOn)
            {
                var started = Stopwatch.GetTimestamp();
                Capture();
                _work += Stopwatch.GetTimestamp() - started;
            }
        }

        process.Refresh();
        var time = watch.Elapsed.TotalSeconds;
        var milliseconds = 1000.0 / Stopwatch.Frequency;
        var result = string.Format(CultureInfo.InvariantCulture,
            "{0} {1}x{2} {3} frames/s {4:0.0} sent/s {5:0.0} no-free-slot {6} failed {7} main-thread {8:0.00} ms readback {9:0.0} ms processor {10:0} % allocated/frame {11:0} updates/s {12:0} tick {13}",
            isOn ? "shared" : "off", Screen.width, Screen.height, SystemInfo.graphicsDeviceType, _frames / time, _sent / time, _busy, _failed,
            _work * milliseconds / _frames, _latency * milliseconds / Math.Max(1, _sent), (process.TotalProcessorTime - processor).TotalSeconds / time * 100, (GC.GetAllocatedBytesForCurrentThread() - memory) / (double)_frames, _updates / time, Environment.GetEnvironmentVariable("CANOPY_TRY_TICK") ?? "none");
        File.AppendAllText(Environment.GetEnvironmentVariable("CANOPY_TRY_RESULT"), result + "\n");
        AsyncGPUReadback.WaitAllRequests();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.Exit(0);
#endif
    }

    private void Prepare()
    {
        _shader = Resources.Load<ComputeShader>("CanopyNv12");
        var width = Screen.width;
        var height = Screen.height;
        _stride = (width + 3) / 4 * 4;
        var words = _stride * (height + (height + 1) / 2) / 4;
        _source = new RenderTexture(width, height, 0, RenderTextureFormat.BGRA32);
        _source.Create();

        for (var slot = 0; slot < SlotCount; slot++)
        {
            _slots[slot] = new NativeArray<uint>(words, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            _buffers[slot] = new GraphicsBuffer(GraphicsBuffer.Target.Structured, words, sizeof(uint));
            _free.Enqueue(slot);
        }

        fixed (byte* header = _header)
        {
            *(int*)header = HeaderSize - 4 + words * 4;
            *(uint*)(header + 4) = Mark;
            *(int*)(header + 8) = width;
            *(int*)(header + 12) = height;
            *(int*)(header + 16) = _stride;
        }

        _shader.SetTexture(0, "Source", _source);
        _shader.SetInt("Width", width);
        _shader.SetInt("Height", height);
        _shader.SetInt("Stride", _stride);
        _shader.SetInt("IsLinear", _source.sRGB ? 1 : 0);
        _shader.SetInt("IsFlipped", SystemInfo.graphicsUVStartsAtTop ? 0 : 1);
        _socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true, SendBufferSize = 4 * 1024 * 1024 };
        _socket.Connect(IPAddress.Loopback, int.Parse(Environment.GetEnvironmentVariable("CANOPY_TRY_PORT"), CultureInfo.InvariantCulture));
        _thread = new Thread(Send) { IsBackground = true, Name = "Canopy pictures" };
        _thread.Start();
    }

    private void Capture()
    {
        if (!_free.TryDequeue(out var slot))
        {
            _busy++;
            return;
        }

        ScreenCapture.CaptureScreenshotIntoRenderTexture(_source);
        _shader.SetBuffer(0, "Target", _buffers[slot]);
        _shader.Dispatch(0, (_stride / 4 + 7) / 8, ((Screen.height + 1) / 2 + 7) / 8, 1);
        var started = Stopwatch.GetTimestamp();
        AsyncGPUReadback.RequestIntoNativeArray(ref _slots[slot], _buffers[slot], request =>
        {
            _latency += Stopwatch.GetTimestamp() - started;

            if (request.hasError)
            {
                _failed++;
                _free.Enqueue(slot);
                return;
            }

            _ready.Add(slot);
        });
    }

    private void Send()
    {
        foreach (var slot in _ready.GetConsumingEnumerable())
        {
            var picture = new ReadOnlySpan<byte>(NativeArrayUnsafeUtility.GetUnsafeBufferPointerWithoutChecks(_slots[slot]), _slots[slot].Length * sizeof(uint));

            try
            {
                SendAll(_header);
                SendAll(picture);
            }
            catch (SocketException)
            {
                return;
            }

            Interlocked.Increment(ref _sent);
            _free.Enqueue(slot);
        }
    }

    private void SendAll(ReadOnlySpan<byte> bytes)
    {
        while (bytes.Length > 0)
        {
            bytes = bytes[_socket.Send(bytes)..];
        }
    }

#if UNITY_EDITOR_OSX
    [System.Runtime.InteropServices.DllImport("CanopySurface")]
    private static extern void CanopySurface_KeepAwake(int isOn);
#endif

    private void OnDestroy()
    {
        _ready.CompleteAdding();
        _socket?.Dispose();
        _thread?.Join();

        for (var slot = 0; slot < SlotCount && _buffers[slot] != null; slot++)
        {
            _buffers[slot].Dispose();
            _slots[slot].Dispose();
        }
    }
}
