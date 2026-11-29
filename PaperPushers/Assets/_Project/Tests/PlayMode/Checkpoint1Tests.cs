using System.Collections;
using System.IO;
using NUnit.Framework;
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
    /// SETUP.md Checkpoint 1, driven with simulated keyboard/mouse input (Input System test fixture):
    /// spawn → walk → sprint → turn with the mouse → third person (V) → jump → leave.
    /// Records a video + screenshots to TestResults/Captures/Checkpoint1 (encode with CaptureEncoder).
    ///
    /// Runs at a fixed 30 fps game clock (Time.captureFramerate) so distances are deterministic.
    /// </summary>
    public class Checkpoint1Tests : InputTestFixture
    {
        private const string SceneName = "Office_PaperclipCo";
        private const int Fps = 30;
        private const float WalkSpeed = 4f;     // PlayerController defaults
        private const float SprintSpeed = 6.5f;

        private Keyboard _keyboard;
        private Mouse _mouse;
        private FrameRecorder _recorder;

        public override void Setup()
        {
            base.Setup();
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _mouse = InputSystem.AddDevice<Mouse>();
            _keyboard.MakeCurrent();
            _mouse.MakeCurrent();
        }

        public override void TearDown()
        {
            if (_recorder != null)
            {
                _recorder.StopRecording();
                Object.Destroy(_recorder.gameObject);
            }
            if (ConnectionManager.Instance != null)
                ConnectionManager.Instance.Disconnect();
            Time.captureFramerate = 0;
            base.TearDown();
        }

        [UnityTest]
        public IEnumerator WalkSprintLookThirdPersonJumpAndLeave()
        {
            Time.captureFramerate = Fps;
            SceneManager.LoadScene(SceneName, LoadSceneMode.Single);
            yield return Frames(2);

            string dir = CaptureDir("Checkpoint1");
            _recorder = FrameRecorder.Create(dir, FrameRecorder.CaptureSource.MainCamera, fps: 15f);
            _recorder.StartRecording();

            // ---- Overview camera before connecting
            Camera overview = Camera.main;
            Assert.That(overview, Is.Not.Null, "scene should start with the overview camera");
            yield return Frames(15);
            _recorder.Shot("01-overview-before-host");

            // ---- Host and spawn
            ConnectionManager cm = ConnectionManager.Instance;
            Assert.That(cm.HostLocal(), Is.True);
            PlayerController player = null;
            for (int i = 0; i < Fps * 5 && player == null; i++)
            {
                foreach (PlayerController p in Object.FindObjectsByType<PlayerController>())
                {
                    if (p.IsOwner)
                        player = p;
                }
                yield return null;
            }
            Assert.That(player, Is.Not.Null, "an owned player should spawn after hosting");
            yield return Frames(10); // settle onto the floor

            Assert.That(overview.gameObject.activeInHierarchy, Is.False, "overview camera should switch off");
            Assert.That(ActiveCameraCount(), Is.EqualTo(1), "exactly one camera should render");
            Assert.That(Camera.main.transform.IsChildOf(player.transform), Is.True, "Camera.main should be the player's camera");
            _recorder.Shot("02-spawned-first-person");

            // ---- Walk forward 1 s — from a known clear aisle (the spawn point varies with earlier tests).
            var cc = player.GetComponent<CharacterController>();
            cc.enabled = false;
            player.transform.SetPositionAndRotation(new Vector3(2.5f, 0.08f, -8f), Quaternion.identity);
            cc.enabled = true;
            yield return Frames(10);
            Vector3 p0 = player.transform.position;
            Press(_keyboard.wKey, queueEventOnly: true);
            yield return Frames(Fps);
            AssertAnimating(player, "Locomotion", WalkSpeed, "walking");
            Release(_keyboard.wKey, queueEventOnly: true);
            yield return Frames(2);
            float walked = Flat(player.transform.position - p0).magnitude;
            Assert.That(walked, Is.InRange(WalkSpeed * 0.8f, WalkSpeed * 1.15f), $"walk 1 s ≈ {WalkSpeed} m (was {walked:F2})");
            _recorder.Shot("03-after-walk");

            // ---- Sprint forward 1 s
            p0 = player.transform.position;
            Press(_keyboard.leftShiftKey, queueEventOnly: true);
            Press(_keyboard.wKey, queueEventOnly: true);
            yield return Frames(Fps);
            AssertAnimating(player, "Locomotion", SprintSpeed, "sprinting");
            Release(_keyboard.wKey, queueEventOnly: true);
            Release(_keyboard.leftShiftKey, queueEventOnly: true);
            yield return Frames(2);
            float sprinted = Flat(player.transform.position - p0).magnitude;
            Assert.That(sprinted, Is.InRange(SprintSpeed * 0.8f, SprintSpeed * 1.15f), $"sprint 1 s ≈ {SprintSpeed} m (was {sprinted:F2})");
            Assert.That(sprinted, Is.GreaterThan(walked * 1.3f), "sprint should be clearly faster than walking");
            _recorder.Shot("04-after-sprint");

            // ---- Turn right ~90° with the mouse (30 frames × 30 px × 0.1 sensitivity)
            Assert.That(PlayerController.LocalCursorCaptured, Is.True, "cursor should be captured while playing");
            float yaw0 = player.transform.eulerAngles.y;
            for (int i = 0; i < Fps; i++)
            {
                Set(_mouse.delta, new Vector2(30f, 0f), queueEventOnly: true);
                yield return null;
            }
            yield return Frames(2);
            float turned = Mathf.DeltaAngle(yaw0, player.transform.eulerAngles.y);
            Assert.That(turned, Is.InRange(80f, 100f), $"mouse look should turn ~90° (was {turned:F1}°)");
            _recorder.Shot("05-turned-right");

            // ---- Third person (V)
            Camera cam = Camera.main;
            PressAndRelease(_keyboard.vKey, queueEventOnly: true);
            yield return Frames(3);
            Assert.That(cam.transform.localPosition.z, Is.LessThan(-1f), "V should pull the camera behind the player");
            yield return Frames(10);
            _recorder.Shot("06-third-person");

            // Run a little in third person so the video shows the character running.
            Press(_keyboard.wKey, queueEventOnly: true);
            yield return Frames(Fps / 2);
            _recorder.Shot("06b-third-person-running");
            Release(_keyboard.wKey, queueEventOnly: true);
            yield return Frames(15);
            Assert.That(CharacterLookTests.State(Anim(player).Animator), Is.EqualTo("Locomotion"));
            Assert.That(Anim(player).Speed, Is.LessThan(0.5f), "standing still → idle");

            // ---- Jump
            float groundY = player.transform.position.y;
            float peakY = groundY;
            PressAndRelease(_keyboard.spaceKey, queueEventOnly: true);
            bool sawAirborne = false;
            for (int i = 0; i < Fps; i++)
            {
                peakY = Mathf.Max(peakY, player.transform.position.y);
                sawAirborne |= CharacterLookTests.State(Anim(player).Animator) == "Airborne";
                if (i == 9)
                    _recorder.Shot("07-jump-peak");
                yield return null;
            }
            Assert.That(sawAirborne, Is.True, "jumping should play the airborne animation");
            yield return Frames(Fps / 2);
            Assert.That(peakY - groundY, Is.InRange(0.7f, 1.3f), $"jump should reach ~1 m (was {peakY - groundY:F2})");
            Assert.That(Mathf.Abs(player.transform.position.y - groundY), Is.LessThan(0.05f), "should land back on the floor");

            // Back to first person.
            PressAndRelease(_keyboard.vKey, queueEventOnly: true);
            yield return Frames(3);
            Assert.That(cam.transform.localPosition, Is.EqualTo(Vector3.zero), "V again should return to first person");

            // ---- Leave → back to overview
            cm.Disconnect();
            for (int i = 0; i < Fps * 3 && cm.IsBusy; i++)
                yield return null;
            yield return Frames(10);
            Assert.That(cm.IsBusy, Is.False, "Leave should stop networking");
            Assert.That(overview.gameObject.activeInHierarchy, Is.True, "overview camera should come back after leaving");
            Assert.That(Object.FindObjectsByType<PlayerController>(), Is.Empty, "player should despawn");
            _recorder.Shot("08-left-back-to-overview");
            yield return Frames(10);
        }

        // ------------------------------------------------------------------ helpers

        private static IEnumerator Frames(int count)
        {
            for (int i = 0; i < count; i++)
                yield return null;
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        private static CharacterAnimator Anim(PlayerController p) => p.GetComponentInChildren<CharacterAnimator>();

        private static void AssertAnimating(PlayerController p, string state, float expectedSpeed, string what)
        {
            CharacterAnimator a = Anim(p);
            Assert.That(a, Is.Not.Null, "player should have a CharacterAnimator");
            Assert.That(CharacterLookTests.State(a.Animator), Is.EqualTo(state), $"{what}: animator state");
            Assert.That(a.Speed, Is.EqualTo(expectedSpeed).Within(expectedSpeed * 0.15f), $"{what}: animation speed should match movement");
        }

        /// <summary>Cameras that draw the world (the first-person viewmodel overlay only clears depth, so it isn't one).</summary>
        private static int ActiveCameraCount()
        {
            int n = 0;
            foreach (Camera c in Camera.allCameras)
            {
                if (c.isActiveAndEnabled && c.clearFlags != CameraClearFlags.Depth)
                    n++;
            }
            return n;
        }

        internal static string CaptureDir(string name)
        {
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "TestResults", "Captures", name));
            if (Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
            return dir;
        }
    }
}
