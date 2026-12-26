#if UNITY_EDITOR_OSX
using System;
using System.Runtime.InteropServices;
using UnityEditor;

/// <summary>With -canopyHidden on the command line, the Editor runs without showing a window or a Dock icon.</summary>
[InitializeOnLoad]
internal static class CanopyHiddenEditor
{
    [DllImport("CanopySurface")] private static extern void CanopySurface_HideEditor();

    static CanopyHiddenEditor()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "-canopyHidden") >= 0)
        {
            CanopySurface_HideEditor();
        }
    }
}
#endif
