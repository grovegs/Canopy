using System;
using System.IO;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;

namespace GroveGames.Canopy.Unity
{
    // Looks for the Canopy tab of this project on its own thread, and tries again whenever the connection ends.
    internal sealed class CanopyLink : IDisposable
    {
        private const int RetryDelay = 500;

        private readonly RemoteInput _input;
        private readonly string _path;
        private readonly Thread _thread;
        private readonly ManualResetEventSlim _stop;
        private volatile Socket? _socket;
        private volatile bool _isConnected;

        public bool IsConnected => _isConnected;

        public CanopyLink(RemoteInput input, string socketPath)
        {
            _input = input;
            _path = socketPath;
            _stop = new ManualResetEventSlim();
            _thread = new Thread(Run) { IsBackground = true, Name = "Canopy" };
            _thread.Start();
        }

        public void Dispose()
        {
            _stop.Set();
            Interrupt();
            _thread.Join();
            _stop.Dispose();
        }

        private void Interrupt()
        {
            try
            {
                _socket?.Shutdown(SocketShutdown.Both);
            }
            catch (Exception exception) when (exception is SocketException or ObjectDisposedException)
            {
                // Already closed.
            }
        }

        private void Run()
        {
            while (!_stop.IsSet)
            {
                if (File.Exists(_path))
                {
                    Connect();
                }

                _stop.Wait(RetryDelay);
            }
        }

        private void Connect()
        {
            try
            {
                using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                socket.Connect(new UnixDomainSocketEndPoint(_path));
                _socket = socket;

                try
                {
                    if (!_stop.IsSet)
                    {
                        Read(socket);
                    }
                }
                finally
                {
                    // The plugin has to let go before the descriptor is closed and used for something else.
                    _isConnected = false;
                    _socket = null;
                    SurfacePlugin.SetSocket(-1);
                }
            }
            catch (Exception exception) when (exception is SocketException or ObjectDisposedException)
            {
                // Canopy is not running, or was closed.
            }
        }

        private void Read(Socket socket)
        {
            var buffer = new byte[GameMessage.Size];

            while (true)
            {
                for (var read = 0; read < buffer.Length;)
                {
                    var count = socket.Receive(buffer, read, buffer.Length - read, SocketFlags.None);

                    if (count == 0)
                    {
                        return;
                    }

                    read += count;
                }

                var message = MemoryMarshal.Read<GameMessage>(buffer);

                switch (message.Kind)
                {
                    // A tab serves one game at a time, and a connection may wait for its turn until this arrives.
                    case GameMessageKind.Welcome:
                        SurfacePlugin.SetSocket((int)socket.Handle);
                        _isConnected = true;
                        break;
                    case GameMessageKind.Release:
                        SurfacePlugin.Release((int)message.A);
                        break;
                    default:
                        _input.Enqueue(message);
                        break;
                }
            }
        }
    }
}
