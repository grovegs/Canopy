using System;
using System.Collections;
using UnityEditor;
using UnityEngine;

namespace GroveGames.Canopy.Unity
{
    internal sealed class GameStream : MonoBehaviour
    {
        private const int DefaultFrameRate = 60;

        private static readonly EditorApplication.CallbackFunction? s_wakeEditor = (EditorApplication.CallbackFunction?)Delegate.CreateDelegate(typeof(EditorApplication.CallbackFunction), typeof(EditorApplication), "SignalTick", false, false);

        private readonly RemoteInput _input;
        private CanopyLink? _link;
        private RenderTexture? _target;
        private bool _isStreaming;
        private bool _runInBackground;
        private int _frameRate;
        private int _vSyncCount;

        public GameStream()
        {
            _input = new RemoteInput();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Create()
        {
            var gameObject = new GameObject("Canopy") { hideFlags = HideFlags.HideInHierarchy };
            DontDestroyOnLoad(gameObject);
            gameObject.AddComponent<GameStream>();
        }

        private void OnEnable()
        {
            SurfacePlugin.SetSocket(-1);
            var key = ProjectKey.Get();
            SurfacePlugin.SetService(ProjectKey.GetSurfaceService(key));
            _link = new CanopyLink(_input, ProjectKey.GetSocketPath(key));
            StartCoroutine(Capture());
        }

        private void OnDisable()
        {
            StopStreaming();
            _link?.Dispose();
            _link = null;
        }

        private void Update()
        {
            var isConnected = _link is { IsConnected: true };

            if (isConnected && !_isStreaming)
            {
                StartStreaming();
            }
            else if (!isConnected && _isStreaming)
            {
                StopStreaming();
            }
        }

        private void StartStreaming()
        {
            _isStreaming = true;
            _runInBackground = Application.runInBackground;
            _frameRate = Application.targetFrameRate;
            Application.runInBackground = true;

            _vSyncCount = QualitySettings.vSyncCount;
            QualitySettings.vSyncCount = 0;

            if (_frameRate <= 0)
            {
                Application.targetFrameRate = DefaultFrameRate;
            }

            SurfacePlugin.KeepAwake(true);
            EditorApplication.update += s_wakeEditor;
            _input.Start();
        }

        private void StopStreaming()
        {
            if (!_isStreaming)
            {
                return;
            }

            _isStreaming = false;
            _input.Stop();
            EditorApplication.update -= s_wakeEditor;
            SurfacePlugin.KeepAwake(false);
            SurfacePlugin.SetSource(IntPtr.Zero);
            ReleaseTarget();
            Application.runInBackground = _runInBackground;
            Application.targetFrameRate = _frameRate;
            QualitySettings.vSyncCount = _vSyncCount;
        }

        private IEnumerator Capture()
        {
            var endOfFrame = Application.isBatchMode ? null : new WaitForEndOfFrame();

            while (true)
            {
                yield return endOfFrame;

                if (_isStreaming)
                {
                    PrepareTarget();
                    ScreenCapture.CaptureScreenshotIntoRenderTexture(_target);
                    GL.IssuePluginEvent(SurfacePlugin.GetRenderEvent(), 0);
                }
            }
        }

        private void PrepareTarget()
        {
            if (_target != null && _target.width == Screen.width && _target.height == Screen.height)
            {
                return;
            }

            var target = new RenderTexture(Screen.width, Screen.height, 0, RenderTextureFormat.BGRA32) { name = "Canopy", hideFlags = HideFlags.HideAndDontSave };
            target.Create();
            SurfacePlugin.SetSource(target.GetNativeTexturePtr());
            ReleaseTarget();
            _target = target;
            _input.SetSize(target.width, target.height);
        }

        private void ReleaseTarget()
        {
            if (_target == null)
            {
                return;
            }

            _target.Release();
            Destroy(_target);
            _target = null;
        }
    }
}
