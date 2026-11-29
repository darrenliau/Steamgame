using System;
using System.Collections;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace PaperPushers.Diagnostics
{
    /// <summary>
    /// Saves PNG frames (for video) and named screenshots for automated tests and bot runs.
    /// Output layout under <see cref="Directory"/>:
    ///   frames/frame_00001.png …  + frames/index.csv (frame, utcMilliseconds)
    ///   shots/&lt;name&gt;.png
    /// The editor's CaptureEncoder turns frames/ into an .mp4.
    /// </summary>
    public class FrameRecorder : MonoBehaviour
    {
        public enum CaptureSource
        {
            /// <summary>Render Camera.main into a texture. Works in batch-mode editor tests; no IMGUI.</summary>
            MainCamera,
            /// <summary>Grab the whole window at end of frame (includes IMGUI). Needs a real window (builds).</summary>
            Screen,
        }

        public string Directory { get; private set; }
        public CaptureSource Source { get; private set; }
        public int FrameCount { get; private set; }

        private int _width;
        private int _height;
        private float _interval;
        private float _nextCaptureTime;
        private bool _recording;
        private StreamWriter _index;
        private RenderTexture _rt;
        private Texture2D _readback;
        private static readonly WaitForEndOfFrame EndOfFrame = new WaitForEndOfFrame();

        /// <summary>Create a recorder. Call <see cref="StartRecording"/> to begin saving frames.</summary>
        public static FrameRecorder Create(string directory, CaptureSource source, int width = 960, int height = 540, float fps = 15f)
        {
            var go = new GameObject("FrameRecorder");
            DontDestroyOnLoad(go);
            FrameRecorder rec = go.AddComponent<FrameRecorder>();
            rec.Directory = directory;
            rec.Source = source;
            rec._width = width - width % 2;   // video encoders need even sizes
            rec._height = height - height % 2;
            rec._interval = 1f / Mathf.Max(1f, fps);
            System.IO.Directory.CreateDirectory(Path.Combine(directory, "frames"));
            System.IO.Directory.CreateDirectory(Path.Combine(directory, "shots"));
            return rec;
        }

        public void StartRecording()
        {
            if (_recording)
                return;
            _index = new StreamWriter(Path.Combine(Directory, "frames", "index.csv"), append: false);
            _index.WriteLine("frame,utcMs");
            _recording = true;
            _nextCaptureTime = Time.time;
            StartCoroutine(RecordLoop());
        }

        public void StopRecording()
        {
            _recording = false;
            _index?.Dispose();
            _index = null;
        }

        /// <summary>
        /// Save a named screenshot: immediately for camera capture (so it shows exactly this moment),
        /// or at the end of this frame for screen capture (the window must finish drawing first).
        /// </summary>
        public void Shot(string name)
        {
            if (Source == CaptureSource.MainCamera)
                WriteShot(name);
            else
                StartCoroutine(ShotRoutine(name));
        }

        /// <summary>Save a named screenshot rendered from another camera (e.g. a test "CCTV" view). Works on disabled cameras.</summary>
        public void ShotFrom(Camera camera, string name)
        {
            byte[] png = RenderCamera(camera);
            if (png != null)
                File.WriteAllBytes(Path.Combine(Directory, "shots", name + ".png"), png);
        }

        private IEnumerator ShotRoutine(string name)
        {
            yield return EndOfFrame;
            WriteShot(name);
        }

        private void WriteShot(string name)
        {
            byte[] png = CapturePng();
            if (png != null)
                File.WriteAllBytes(Path.Combine(Directory, "shots", name + ".png"), png);
        }

        private IEnumerator RecordLoop()
        {
            while (_recording)
            {
                // WaitForEndOfFrame never fires in batch mode; camera capture doesn't need it.
                yield return Source == CaptureSource.Screen ? EndOfFrame : null;
                if (!_recording || Time.time + 0.0001f < _nextCaptureTime)
                    continue;
                _nextCaptureTime += _interval;
                // If we fell behind (slow frame), don't burst-capture to catch up.
                if (_nextCaptureTime < Time.time)
                    _nextCaptureTime = Time.time + _interval;

                byte[] png = CapturePng();
                if (png == null)
                    continue;
                FrameCount++;
                File.WriteAllBytes(Path.Combine(Directory, "frames", $"frame_{FrameCount:D5}.png"), png);
                long ms = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                _index?.WriteLine(FrameCount.ToString(CultureInfo.InvariantCulture) + "," + ms.ToString(CultureInfo.InvariantCulture));
            }
        }

        private byte[] CapturePng()
        {
            return Source == CaptureSource.Screen ? CaptureScreen() : CaptureMainCamera();
        }

        private byte[] CaptureScreen()
        {
            Texture2D tex = ScreenCapture.CaptureScreenshotAsTexture();
            if (tex == null)
                return null;
            try
            {
                return tex.EncodeToPNG();
            }
            finally
            {
                Destroy(tex);
            }
        }

        private byte[] CaptureMainCamera() => RenderCamera(Camera.main);

        /// <summary>Enabled overlay cameras under <paramref name="cam"/> (e.g. first-person hands), drawn on top.</summary>
        private static Camera[] Overlays(Camera cam)
        {
            var list = new System.Collections.Generic.List<Camera>();
            foreach (Camera c in cam.GetComponentsInChildren<Camera>())
            {
                if (c != cam && c.enabled && c.gameObject.activeInHierarchy)
                    list.Add(c);
            }
            list.Sort((a, b) => a.depth.CompareTo(b.depth));
            return list.ToArray();
        }

        private byte[] RenderCamera(Camera cam)
        {
            if (cam == null)
                return null;

            if (_rt == null)
            {
                _rt = new RenderTexture(_width, _height, 24, RenderTextureFormat.ARGB32);
                _readback = new Texture2D(_width, _height, TextureFormat.RGB24, false);
            }

            RenderTexture previousTarget = cam.targetTexture;
            RenderTexture previousActive = RenderTexture.active;
            try
            {
                cam.targetTexture = _rt;
                cam.Render();
                foreach (Camera overlay in Overlays(cam))
                {
                    RenderTexture prev = overlay.targetTexture;
                    overlay.targetTexture = _rt;
                    overlay.Render();
                    overlay.targetTexture = prev;
                }
                RenderTexture.active = _rt;
                _readback.ReadPixels(new Rect(0, 0, _width, _height), 0, 0);
                _readback.Apply(false);
                return _readback.EncodeToPNG();
            }
            finally
            {
                cam.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
            }
        }

        private void OnDestroy()
        {
            StopRecording();
            if (_rt != null)
                _rt.Release();
            if (_rt != null)
                Destroy(_rt);
            if (_readback != null)
                Destroy(_readback);
        }
    }
}
