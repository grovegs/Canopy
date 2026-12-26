using System;
using System.Collections;
using UnityEngine;

namespace GroveGames.Canopy.Unity
{
    // Shares the Game view while Canopy is connected, and changes nothing about the game otherwise.
    internal sealed class GameStream : MonoBehaviour
    {
        private const int DefaultFrameRate = 60;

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
            // Not HideAndDontSave: such an object outlives Play mode and would keep streaming.
            var gameObject = new GameObject("Canopy") { hideFlags = HideFlags.HideInHierarchy };
            DontDestroyOnLoad(gameObject);
            gameObject.AddComponent<GameStream>();
        }

        private void OnEnable()
        {
            // Unity loads a plugin only on the main thread, and the link uses it from its own.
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

            // The Game view ignores vertical sync, and with it on Unity ignores the target frame rate too.
            _vSyncCount = QualitySettings.vSyncCount;
            QualitySettings.vSyncCount = 0;

            if (_frameRate <= 0)
            {
                Application.targetFrameRate = DefaultFrameRate;
            }

            SurfacePlugin.KeepAwake(true);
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
            SurfacePlugin.KeepAwake(false);
            SurfacePlugin.SetSource(IntPtr.Zero);
            ReleaseTarget();
            Application.runInBackground = _runInBackground;
            Application.targetFrameRate = _frameRate;
            QualitySettings.vSyncCount = _vSyncCount;
        }

        private IEnumerator Capture()
        {
            // Batch mode never reaches the end of a frame.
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
