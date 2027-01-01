using System;
using System.Runtime.InteropServices;

namespace GroveGames.Canopy.Unity
{
    internal static class SurfacePlugin
    {
        private const string Library = "CanopySurface";

        public static void SetSource(IntPtr texture)
        {
            CanopySurface_SetSource(texture);
        }

        public static void SetService(string name)
        {
            CanopySurface_SetService(name);
        }

        public static void SetSocket(int socket)
        {
            CanopySurface_SetSocket(socket);
        }

        public static void Release(int slot)
        {
            CanopySurface_Release(slot);
        }

        public static void KeepAwake(bool isOn)
        {
            CanopySurface_KeepAwake(isOn ? 1 : 0);
        }

        public static IntPtr GetRenderEvent()
        {
            return CanopySurface_RenderEvent();
        }

        [DllImport(Library)]
        private static extern void CanopySurface_SetSource(IntPtr texture);

        [DllImport(Library)]
        private static extern void CanopySurface_SetService([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

        [DllImport(Library)]
        private static extern void CanopySurface_SetSocket(int socket);

        [DllImport(Library)]
        private static extern void CanopySurface_Release(int slot);

        [DllImport(Library)]
        private static extern void CanopySurface_KeepAwake(int isOn);

        [DllImport(Library)]
        private static extern IntPtr CanopySurface_RenderEvent();
    }
}
