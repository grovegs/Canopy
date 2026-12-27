using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace GroveGames.Canopy.Unity
{
    // Canopy names a tab's socket after the project folder, so each game finds its own tab.
    internal static class ProjectKey
    {
        private const int KeyBytes = 8;

        public static string Get()
        {
            var directory = Resolve(Path.GetDirectoryName(Application.dataPath)!);
            using var algorithm = SHA256.Create();
            var hash = algorithm.ComputeHash(Encoding.UTF8.GetBytes(directory));
            return BitConverter.ToString(hash, 0, KeyBytes).Replace("-", string.Empty).ToLowerInvariant();
        }

        public static string GetDirectory(string key)
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".canopy", "projects", key);
        }

        public static string GetSocketPath(string key)
        {
            return Path.Combine(GetDirectory(key), "game.sock");
        }

        public static string GetSurfaceService(string key)
        {
            return "com.grovegames.canopy.surfaces." + key;
        }

        private static string Resolve(string path)
        {
            var resolved = realpath(path, IntPtr.Zero);

            if (resolved == IntPtr.Zero)
            {
                return path;
            }

            var result = Marshal.PtrToStringUTF8(resolved);
            free(resolved);
            return result;
        }

        [DllImport("libc")]
        private static extern IntPtr realpath([MarshalAs(UnmanagedType.LPUTF8Str)] string path, IntPtr buffer);

        [DllImport("libc")]
        private static extern void free(IntPtr pointer);
    }
}
