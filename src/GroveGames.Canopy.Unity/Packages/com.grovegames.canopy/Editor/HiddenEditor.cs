using System;
using System.Runtime.InteropServices;
using UnityEditor;

namespace GroveGames.Canopy.Unity.Editor
{
    [InitializeOnLoad]
    internal static class HiddenEditor
    {
        private const string Argument = "-canopyHidden";

        public static bool IsHidden => Array.IndexOf(Environment.GetCommandLineArgs(), Argument) >= 0;

        static HiddenEditor()
        {
            if (IsHidden)
            {
                CanopySurface_HideEditor(ProjectKey.GetDirectory(ProjectKey.Get()));
            }
        }

        [DllImport("CanopySurface")]
        private static extern void CanopySurface_HideEditor([MarshalAs(UnmanagedType.LPUTF8Str)] string directory);
    }
}
