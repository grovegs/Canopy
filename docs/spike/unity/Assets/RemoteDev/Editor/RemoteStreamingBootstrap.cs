using UnityEditor;
using UnityEngine;

namespace GroveGames.RemoteDev.Editor
{
    /// <summary>
    /// Spawns the Render Streaming rig whenever the Editor enters Play Mode, so no scene has to contain it.
    /// The rig is a prefab you make once: SignalingManager + Broadcast + VideoStreamSender (Source: Screen) + InputReceiver.
    /// Toggle per machine with Tools > Remote Dev > Stream Play Mode.
    /// </summary>
    [InitializeOnLoad]
    internal static class RemoteStreamingBootstrap
    {
        private const string PrefabPath = "Assets/RemoteDev/RemoteStreaming.prefab";
        private const string EnabledKey = "GroveGames.RemoteDev.StreamPlayMode";
        private const string MenuPath = "Tools/Remote Dev/Stream Play Mode";

        static RemoteStreamingBootstrap()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        }

        private static bool Enabled
        {
            get => EditorPrefs.GetBool(EnabledKey, true);
            set => EditorPrefs.SetBool(EnabledKey, value);
        }

        [MenuItem(MenuPath)]
        private static void Toggle() => Enabled = !Enabled;

        [MenuItem(MenuPath, true)]
        private static bool ToggleValidate()
        {
            Menu.SetChecked(MenuPath, Enabled);
            return true;
        }

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !Enabled)
            {
                return;
            }

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null)
            {
                Debug.LogWarning($"[RemoteDev] No streaming rig at {PrefabPath}; Play Mode is not streamed.");
                return;
            }

            // Keep running and rendering while the Editor window is in the background.
            Application.runInBackground = true;

            var rig = Object.Instantiate(prefab);
            rig.name = prefab.name;
            Object.DontDestroyOnLoad(rig);
        }
    }
}
