using System;
using System.Net.Sockets;
using UnityEngine;

namespace GroveGames.Canopy.Unity
{
    internal interface IGamePictures : IDisposable
    {
        void Connect(Socket socket);
        void Disconnect();
        void Release(int slot);
        void SetPaused(bool isPaused);
        void SetActive(bool isActive);
        void SetSource(RenderTexture? source);
        void Capture();
    }
}
