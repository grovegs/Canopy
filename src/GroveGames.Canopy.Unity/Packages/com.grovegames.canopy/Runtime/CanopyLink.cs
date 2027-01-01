using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace GroveGames.Canopy.Unity
{
    internal sealed class CanopyLink : IDisposable
    {
        private const int RetryDelay = 500;

        private readonly RemoteInput _input;
        private readonly IGamePictures _pictures;
        private readonly string _socketPath;
        private readonly string _portPath;
        private readonly Thread _thread;
        private readonly ManualResetEventSlim _stop;
        private volatile Socket? _socket;
        private volatile bool _isConnected;

        public bool IsConnected => _isConnected;

        public CanopyLink(RemoteInput input, IGamePictures pictures, string socketPath, string portPath)
        {
            _input = input;
            _pictures = pictures;
            _socketPath = socketPath;
            _portPath = portPath;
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
            }
        }

        private void Run()
        {
            while (!_stop.IsSet)
            {
                if (File.Exists(_socketPath) || File.Exists(_portPath))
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
                using var socket = File.Exists(_socketPath) ? OpenSocket() : OpenPort();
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
                    // The pictures have to let go before the descriptor is closed and used for something else.
                    _isConnected = false;
                    _socket = null;
                    _pictures.Disconnect();
                }
            }
            catch (Exception exception) when (exception is SocketException or ObjectDisposedException or IOException or FormatException or UnauthorizedAccessException)
            {
            }
        }

        private Socket OpenSocket()
        {
            var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);

            try
            {
                socket.Connect(new UnixDomainSocketEndPoint(_socketPath));
                return socket;
            }
            catch (SocketException)
            {
                socket.Dispose();
                throw;
            }
        }

        private Socket OpenPort()
        {
            var parts = File.ReadAllText(_portPath).Split(' ');
            var port = int.Parse(parts[0], CultureInfo.InvariantCulture);
            var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };

            try
            {
                socket.Connect(new IPEndPoint(IPAddress.Loopback, port));
                socket.Send(Encoding.ASCII.GetBytes(parts[^1]));
                return socket;
            }
            catch (SocketException)
            {
                socket.Dispose();
                throw;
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
                    case GameMessageKind.Welcome:
                        _pictures.Connect(socket);
                        _isConnected = true;
                        break;
                    case GameMessageKind.Release:
                        _pictures.Release((int)message.A);
                        break;
                    case GameMessageKind.Pause:
                        _pictures.SetPaused(message.A == 1);
                        break;
                    default:
                        _input.Enqueue(message);
                        break;
                }
            }
        }
    }
}
