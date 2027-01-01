using System;
using System.Net.Sockets;
using UnityEngine;

namespace GroveGames.Canopy.Unity
{
    internal sealed class SurfacePictures : IGamePictures
    {
        public SurfacePictures(string service)
        {
            SurfacePlugin.SetSocket(-1);
            SurfacePlugin.SetService(service);
        }

        public void Connect(Socket socket)
        {
            SurfacePlugin.SetSocket((int)socket.Handle);
        }

        public void Disconnect()
        {
            SurfacePlugin.SetSocket(-1);
        }

        public void Release(int slot)
        {
            SurfacePlugin.Release(slot);
        }

        public void SetPaused(bool isPaused)
        {
        }

        public void SetActive(bool isActive)
        {
            SurfacePlugin.KeepAwake(isActive);
        }

        public void SetSource(RenderTexture? source)
        {
            SurfacePlugin.SetSource(source != null ? source.GetNativeTexturePtr() : IntPtr.Zero);
        }

        public void Capture()
        {
            GL.IssuePluginEvent(SurfacePlugin.GetRenderEvent(), 0);
        }

        public void Dispose()
        {
        }
    }
}
