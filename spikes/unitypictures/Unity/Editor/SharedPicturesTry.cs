using System;
using System.Globalization;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;

public static class SharedPicturesTry
{
    public static void Run()
    {
        var size = Environment.GetEnvironmentVariable("CANOPY_TRY_SIZE")!.Split('x');
        EditorSettings.enterPlayModeOptionsEnabled = true;
        EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
        EditorSceneManager.OpenScene(AssetDatabase.GUIDToAssetPath(AssetDatabase.FindAssets("t:Scene", new[] { "Assets" })[0]));

        if (Environment.GetEnvironmentVariable("CANOPY_TRY_TICK") is { Length: > 0 } tick)
        {
            var signal = (Action)Delegate.CreateDelegate(typeof(Action), typeof(EditorApplication).GetMethod("SignalTick", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)!);
            EditorApplication.update += () =>
            {
                if (tick != "signal")
                {
                    EditorApplication.QueuePlayerLoopUpdate();
                }

                if (tick != "queue")
                {
                    signal();
                }
            };
        }

        EditorApplication.EnterPlaymode();
        PlayModeWindow.SetCustomRenderingResolution(uint.Parse(size[0], CultureInfo.InvariantCulture), uint.Parse(size[1], CultureInfo.InvariantCulture), "Canopy");
    }
}
