using System;
using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PaperPushers.Appearance;
using PaperPushers.Diagnostics;
using PaperPushers.Networking;
using PaperPushers.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace PaperPushers.Tests
{
    /// <summary>
    /// Phase 6, hosted: draw a face on the drawing screen (your character stands still), Done saves face.png and sends
    /// it; it shows on your head; ten players' faces all arrive intact; "Hide custom drawings" hides them; an empty
    /// face clears yours. Late joiners and kicking are covered by the Checkpoint 2 bot run.
    /// Records TestResults/Captures/Phase6.
    /// </summary>
    public class Phase6FaceTests : InputTestFixture
    {
        private const string SceneName = "Office_PaperclipCo";
        private const int Fps = 30;

        private Keyboard _keyboard;
        private FrameRecorder _recorder;
        private string _dir;

        public override void Setup()
        {
            base.Setup();
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _keyboard.MakeCurrent();
            _dir = Path.Combine(Path.GetTempPath(), "pp-face-play-" + Guid.NewGuid().ToString("N"));
            FaceStorage.DirectoryOverride = _dir;
            FaceStorage.HideCustomDrawings = false;
            AppearanceRegistry.LocalFaceOverride = null;
        }

        public override void TearDown()
        {
            FaceStorage.DirectoryOverride = null;
            FaceStorage.HideCustomDrawings = false;
            if (Directory.Exists(_dir))
                Directory.Delete(_dir, true);
            if (_recorder != null)
            {
                _recorder.StopRecording();
                UnityEngine.Object.Destroy(_recorder.gameObject);
            }
            if (ConnectionManager.Instance != null)
                ConnectionManager.Instance.Disconnect();
            Time.captureFramerate = 0;
            Application.targetFrameRate = -1;
            base.TearDown();
        }

        [UnityTest]
        public IEnumerator DrawShowSyncHideAndClearFaces()
        {
            Time.captureFramerate = Fps;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = Fps;
            SceneManager.LoadScene(SceneName, LoadSceneMode.Single);
            yield return Frames(2);
            _recorder = FrameRecorder.Create(Checkpoint1Tests.CaptureDir("Phase6"), FrameRecorder.CaptureSource.MainCamera, fps: 10f);
            _recorder.StartRecording();

            Assert.That(ConnectionManager.Instance.HostLocal(), Is.True);
            PlayerController player = null;
            for (int i = 0; i < Fps * 5 && player == null; i++)
            {
                player = UnityEngine.Object.FindObjectsByType<PlayerController>().FirstOrDefault(p => p.IsOwner);
                yield return null;
            }
            Assert.That(player, Is.Not.Null);
            yield return Frames(10);
            AppearanceRegistry registry = AppearanceRegistry.Instance;
            DrawingScreen screen = DrawingScreen.Instance;
            PlayerFace face = player.GetComponent<PlayerFace>();
            Assert.That(registry, Is.Not.Null, "Match object has the AppearanceRegistry");
            Assert.That(screen, Is.Not.Null, "scene has the drawing screen");
            Assert.That(face, Is.Not.Null, "Player prefab has a PlayerFace");
            Assert.That(face.ShowingDrawing, Is.False, "no drawing yet: normal face");
            Teleport(player, new Vector3(-3f, 0.08f, -8f), 0f);
            yield return Frames(3);

            // ---- P6.1 draw: the character stands still while the screen is open.
            screen.Open();
            Assert.That(DrawingScreen.IsOpen, Is.True);
            Vector3 before = player.transform.position;
            Press(_keyboard.wKey, queueEventOnly: true);
            yield return Frames(10);
            Release(_keyboard.wKey, queueEventOnly: true);
            Assert.That(Vector3.Distance(before, player.transform.position), Is.LessThan(0.05f), "no walking while drawing");

            screen.SelectBrush(2);
            screen.SelectColour(0); // black eyes
            yield return Stroke(screen, new Vector2(0.28f, 0.66f), new Vector2(0.36f, 0.66f));
            yield return Stroke(screen, new Vector2(0.64f, 0.66f), new Vector2(0.72f, 0.66f));
            screen.SelectColour(4); // red grin
            screen.SelectBrush(1);
            yield return Stroke(screen, new Vector2(0.25f, 0.36f), new Vector2(0.5f, 0.24f), new Vector2(0.75f, 0.36f));
            screen.SelectColour(10); // a blue scribble…
            yield return Stroke(screen, new Vector2(0.1f, 0.9f), new Vector2(0.9f, 0.9f));
            Assert.That(screen.Drawing.Undo(), Is.True, "…undone");
            yield return Frames(2);
            Color32 eye = screen.Texture.GetPixel(Mathf.RoundToInt(0.32f * 256), Mathf.RoundToInt(0.66f * 256));
            Assert.That(eye.a, Is.EqualTo(255), "the canvas texture shows the strokes");
            Assert.That(screen.Texture.GetPixel(128, Mathf.RoundToInt(0.9f * 256)).a, Is.EqualTo(0f), "undo removed the scribble");
            _recorder.Shot("01-drawing-screen");

            // ---- Done: saved to disk and sent to everyone.
            screen.Close(save: true);
            Assert.That(DrawingScreen.IsOpen, Is.False);
            Assert.That(File.Exists(FaceStorage.FilePath), Is.True, "face.png saved (survives a restart)");
            yield return WaitFor(() => registry.FaceCount >= 1, 3f);
            Assert.That(registry.StoredCount, Is.EqualTo(1), "host stored it");
            Assert.That(registry.FaceHash(player.OwnerId), Is.EqualTo(FaceRules.Hash(File.ReadAllBytes(FaceStorage.FilePath))), "everyone got the same image");
            yield return Frames(2);
            Assert.That(face.ShowingDrawing, Is.True, "your drawing is on your head");

            // Look at yourself: third person + a camera in front of your face.
            PressAndRelease(_keyboard.vKey, queueEventOnly: true);
            yield return Frames(5);
            var camGo = new GameObject("FaceCam");
            Camera cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            cam.fieldOfView = 40f;
            Vector3 headPos = player.transform.position + Vector3.up * 1.7f;
            camGo.transform.position = headPos + player.transform.forward * 1.3f + Vector3.up * 0.05f;
            camGo.transform.LookAt(headPos);
            _recorder.ShotFrom(cam, "02-your-face-on-your-head");
            camGo.transform.position = headPos + player.transform.forward * 1.6f + player.transform.right * 1.2f;
            camGo.transform.LookAt(headPos);
            _recorder.ShotFrom(cam, "03-face-from-the-side");

            // ---- P6.2 ten players: every face arrives intact.
            uint[] hashes = new uint[9];
            for (int i = 0; i < 9; i++)
            {
                byte[] png = MakeFace(i);
                hashes[i] = FaceRules.Hash(png);
                Assert.That(registry.ServerStore(100 + i, png), Is.True);
            }
            yield return WaitFor(() => registry.FaceCount >= 10, 5f);
            Assert.That(registry.FaceCount, Is.EqualTo(10), "10 players' faces");
            for (int i = 0; i < 9; i++)
                Assert.That(registry.FaceHash(100 + i), Is.EqualTo(hashes[i]), $"face {i} intact");
            Assert.That(registry.ServerStore(200, new byte[FaceRules.MaxPngBytes + 10]), Is.False, "oversized faces are refused");

            // ---- P6.3 hide custom drawings (local).
            FaceStorage.HideCustomDrawings = true;
            yield return Frames(2);
            Assert.That(face.ShowingDrawing, Is.False, "hidden on this client");
            _recorder.ShotFrom(cam, "04-hide-custom-drawings");
            FaceStorage.HideCustomDrawings = false;
            yield return Frames(2);
            Assert.That(face.ShowingDrawing, Is.True);

            // ---- Clear: an empty drawing gives you your normal face back.
            screen.Open();
            screen.Drawing.Clear();
            screen.Close(save: true);
            yield return WaitFor(() => !registry.TryGetFace(player.OwnerId, out _), 3f);
            Assert.That(registry.TryGetFace(player.OwnerId, out _), Is.False);
            yield return Frames(2);
            Assert.That(face.ShowingDrawing, Is.False);
            Assert.That(File.Exists(FaceStorage.FilePath), Is.False);
            UnityEngine.Object.Destroy(camGo);
        }

        private static IEnumerator Stroke(DrawingScreen screen, params Vector2[] points)
        {
            screen.PenDown(points[0]);
            for (int i = 1; i < points.Length; i++)
            {
                for (int s = 1; s <= 6; s++)
                {
                    screen.PenMove(Vector2.Lerp(points[i - 1], points[i], s / 6f));
                    yield return null;
                }
            }
            yield return null;
        }

        /// <summary>A different simple face per index (as other players would draw).</summary>
        private static byte[] MakeFace(int i)
        {
            var d = new FaceDrawing();
            Color32 ink = FaceDrawing.Palette[(i + 4) % FaceDrawing.Palette.Length];
            d.Stamp(80 + i * 3, 170, 10, ink);
            d.Stamp(176 - i * 3, 170, 10, ink);
            d.Line(70, 80 + i * 4, 186, 80 + i * 4, 4, FaceDrawing.Palette[0]);
            return FaceStorage.EncodePng(d);
        }

        private static void Teleport(PlayerController player, Vector3 position, float yaw)
        {
            var cc = player.GetComponent<CharacterController>();
            cc.enabled = false;
            player.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            cc.enabled = true;
        }

        private static IEnumerator WaitFor(Func<bool> condition, float seconds)
        {
            float deadline = Time.realtimeSinceStartup + seconds;
            while (!condition() && Time.realtimeSinceStartup < deadline)
                yield return null;
        }

        private static IEnumerator Frames(int count)
        {
            for (int i = 0; i < count; i++)
                yield return null;
        }
    }
}
