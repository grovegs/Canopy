using System;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace GroveGames.Canopy.Unity
{
    internal sealed class SharedPictures : IGamePictures
    {
        private const string ShaderPath = "Packages/com.grovegames.canopy/Shaders/CanopyNv12.compute";
        private const int SlotCount = 3;
        private const int ChunkSize = 256 * 1024;
        private const int GroupSize = 8;
        private const int WordPixels = 4;

        private readonly object _lock;
        private readonly Queue<PictureSlot> _ready;
        private readonly List<PictureSlot> _slots;
        private readonly List<PictureSlot> _retired;
        private readonly byte[] _chunk;
        private readonly byte[] _announcement;
        private readonly ComputeShader? _shader;
        private Thread? _thread;
        private bool _isSending;
        private bool _mustAnnounce;
        private volatile bool _isPaused;
        private int _width;
        private int _height;
        private int _stride;

        public SharedPictures()
        {
            _lock = new object();
            _ready = new Queue<PictureSlot>(SlotCount * 2);
            _slots = new List<PictureSlot>(SlotCount);
            _retired = new List<PictureSlot>(SlotCount);
            _chunk = new byte[ChunkSize];
            _announcement = new byte[GameMessage.Size];
            _isPaused = true;
            _shader = SystemInfo.supportsComputeShaders ? AssetDatabase.LoadAssetAtPath<ComputeShader>(ShaderPath) : null;

            if (_shader == null)
            {
                Debug.LogError("Canopy cannot show the game, because this graphics card or driver has no compute shaders.");
            }
        }

        public void Connect(Socket socket)
        {
            lock (_lock)
            {
                _isSending = true;
                _mustAnnounce = _width > 0;
            }

            _thread = new Thread(() => Send(socket)) { IsBackground = true, Name = "Canopy pictures" };
            _thread.Start();
        }

        public void Disconnect()
        {
            lock (_lock)
            {
                _isSending = false;
                Monitor.Pulse(_lock);
            }

            _thread?.Join();
            _thread = null;
            _isPaused = true;
        }

        public void Release(int slot)
        {
        }

        public void SetPaused(bool isPaused)
        {
            _isPaused = isPaused;
        }

        public void SetActive(bool isActive)
        {
        }

        public void SetSource(RenderTexture? source)
        {
            _retired.AddRange(_slots);
            _slots.Clear();
            DisposeRetired();

            if (source == null || _shader == null)
            {
                lock (_lock)
                {
                    _width = 0;
                }

                return;
            }

            _stride = (source.width + WordPixels - 1) / WordPixels * WordPixels;

            for (var slot = 0; slot < SlotCount; slot++)
            {
                _slots.Add(new PictureSlot(source.width, source.height, _stride, OnRead));
            }

            _shader.SetTexture(0, "Source", source);
            _shader.SetInt("Width", source.width);
            _shader.SetInt("Height", source.height);
            _shader.SetInt("Stride", _stride);
            _shader.SetInt("IsLinear", source.sRGB ? 1 : 0);
            _shader.SetInt("IsFlipped", SystemInfo.graphicsUVStartsAtTop ? 0 : 1);

            lock (_lock)
            {
                _width = source.width;
                _height = source.height;
                _mustAnnounce = true;
                Monitor.Pulse(_lock);
            }
        }

        public void Capture()
        {
            DisposeRetired();

            if (_isPaused || _shader == null)
            {
                return;
            }

            foreach (var slot in _slots)
            {
                if (slot.IsBusy)
                {
                    continue;
                }

                slot.IsBusy = true;
                _shader.SetBuffer(0, "Target", slot.Buffer);
                _shader.Dispatch(0, GetGroups(_stride / WordPixels), GetGroups((_height + 1) / 2), 1);
                slot.Read();
                return;
            }
        }

        public void Dispose()
        {
            AsyncGPUReadback.WaitAllRequests();
            SetSource(null);
        }

        private static int GetGroups(int count)
        {
            return (count + GroupSize - 1) / GroupSize;
        }

        private static void SendAll(Socket socket, byte[] buffer, int length)
        {
            for (var sent = 0; sent < length;)
            {
                sent += socket.Send(buffer, sent, length - sent, SocketFlags.None);
            }
        }

        private void DisposeRetired()
        {
            for (var index = _retired.Count - 1; index >= 0; index--)
            {
                if (!_retired[index].IsBusy)
                {
                    _retired[index].Dispose();
                    _retired.RemoveAt(index);
                }
            }
        }

        private void OnRead(PictureSlot slot, bool isRead)
        {
            lock (_lock)
            {
                if (isRead && _isSending)
                {
                    _ready.Enqueue(slot);
                    Monitor.Pulse(_lock);
                    return;
                }
            }

            slot.IsBusy = false;
        }

        private void Send(Socket socket)
        {
            try
            {
                while (TryGetNext(out var slot))
                {
                    if (slot == null)
                    {
                        SendAll(socket, _announcement, _announcement.Length);
                        continue;
                    }

                    try
                    {
                        SendPicture(socket, slot);
                    }
                    finally
                    {
                        slot.IsBusy = false;
                    }
                }
            }
            catch (Exception exception) when (exception is SocketException or ObjectDisposedException)
            {
            }

            lock (_lock)
            {
                _isSending = false;

                while (_ready.Count > 0)
                {
                    _ready.Dequeue().IsBusy = false;
                }
            }
        }

        private bool TryGetNext(out PictureSlot? slot)
        {
            lock (_lock)
            {
                slot = null;

                while (_isSending && !_mustAnnounce && _ready.Count == 0)
                {
                    Monitor.Wait(_lock);
                }

                if (!_isSending)
                {
                    return false;
                }

                if (_mustAnnounce)
                {
                    _mustAnnounce = false;
                    var message = new GameMessage(GameMessageKind.Surfaces, (uint)_width, (uint)_height);
                    MemoryMarshal.Write(_announcement, ref message);
                    return true;
                }

                slot = _ready.Dequeue();
                return true;
            }
        }

        private void SendPicture(Socket socket, PictureSlot slot)
        {
            SendAll(socket, slot.Header, slot.Header.Length);

            for (var sent = 0; sent < slot.Length;)
            {
                var length = Math.Min(_chunk.Length, slot.Length - sent);
                slot.CopyTo(_chunk, sent, length);
                SendAll(socket, _chunk, length);
                sent += length;
            }
        }
    }
}
