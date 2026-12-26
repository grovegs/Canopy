using System;
using System.Runtime.InteropServices;
using UnityEditor;

namespace GroveGames.Canopy.Unity.Editor
{
    [InitializeOnLoad]
    internal static class HiddenEditor
    {
        private const string Argument = "-canopyHidden";

        static HiddenEditor()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), Argument) >= 0)
            {
                CanopySurface_HideEditor(ProjectKey.GetDirectory(ProjectKey.Get()));
            }
        }

        [DllImport("CanopySurface")]
        private static extern void CanopySurface_HideEditor([MarshalAs(UnmanagedType.LPUTF8Str)] string directory);
    }
}
