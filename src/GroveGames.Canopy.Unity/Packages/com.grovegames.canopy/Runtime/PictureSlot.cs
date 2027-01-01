using System;
using System.Runtime.InteropServices;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Rendering;

namespace GroveGames.Canopy.Unity
{
    internal sealed class PictureSlot : IDisposable
    {
        private const uint Mark = 0x3231564E;
        private const int PictureHeaderSize = 16;

        private readonly byte[] _header;
        private readonly GraphicsBuffer _buffer;
        private readonly Action<PictureSlot, bool> _finished;
        private readonly Action<AsyncGPUReadbackRequest> _read;
        private NativeArray<uint> _pixels;
        private volatile bool _isBusy;

        public byte[] Header => _header;
        public GraphicsBuffer Buffer => _buffer;
        public int Length => _pixels.Length * sizeof(uint);

        public bool IsBusy
        {
            get => _isBusy;
            set => _isBusy = value;
        }

        public PictureSlot(int width, int height, int stride, Action<PictureSlot, bool> finished)
        {
            var words = stride * (height + (height + 1) / 2) / sizeof(uint);
            _finished = finished;
            _read = OnRead;
            _pixels = new NativeArray<uint>(words, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            _buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, words, sizeof(uint));
            _header = new byte[GameMessage.Size + PictureHeaderSize];
            var message = new GameMessage(GameMessageKind.Picture, (uint)(PictureHeaderSize + Length), 0);
            MemoryMarshal.Write(_header, ref message);
            var picture = MemoryMarshal.Cast<byte, uint>(_header.AsSpan(GameMessage.Size));
            picture[0] = Mark;
            picture[1] = (uint)width;
            picture[2] = (uint)height;
            picture[3] = (uint)stride;
        }

        public void Read()
        {
            AsyncGPUReadback.RequestIntoNativeArray(ref _pixels, _buffer, _read);
        }

        public unsafe void CopyTo(byte[] target, int start, int length)
        {
            Marshal.Copy((IntPtr)NativeArrayUnsafeUtility.GetUnsafeBufferPointerWithoutChecks(_pixels) + start, target, 0, length);
        }

        public void Dispose()
        {
            _buffer.Dispose();
            _pixels.Dispose();
        }

        private void OnRead(AsyncGPUReadbackRequest request)
        {
            _finished(this, !request.hasError);
        }
    }
}
