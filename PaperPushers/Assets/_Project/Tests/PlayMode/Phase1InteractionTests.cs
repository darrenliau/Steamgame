using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using PaperPushers.AI;
using PaperPushers.Diagnostics;
using PaperPushers.Interaction;
using PaperPushers.Networking;
using PaperPushers.Player;
using PaperPushers.Tasks;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace PaperPushers.Tests
{
    /// <summary>
    /// Phase 1 end to end with simulated input (host): Test Button (P1.1), host-side reach validation,
    /// and a full Power Nap (P1.3/P1.4) including an interruption. Records TestResults/Captures/Phase1.
    /// </summary>
    public class Phase1InteractionTests : InputTestFixture
    {
        private const string SceneName = "Office_PaperclipCo";
        private const int Fps = 30;
        private const float AimDownDegrees = 32f;
        private const float MouseSensitivity = 0.1f;

        private Keyboard _keyboard;
        private Mouse _mouse;
        private FrameRecorder _recorder;
        private float _pitch;

        private int _completions;
        private int _noises;
        private string _toast;
        private int _toastPoints;

        public override void Setup()
        {
            base.Setup();
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _mouse = InputSystem.AddDevice<Mouse>();
            _keyboard.MakeCurrent();
            _mouse.MakeCurrent();
            NoiseSystem.NoiseEmitted += OnNoise;
            TaskStation.LocalTaskCompleted += OnToast;
        }

        public override void TearDown()
        {
            NoiseSystem.NoiseEmitted -= OnNoise;
            TaskStation.LocalTaskCompleted -= OnToast;
            if (TaskSystem.Instance != null)
                TaskSystem.Instance.TaskCompleted -= OnCompleted;
            if (_recorder != null)
            {
                _recorder.StopRecording();
                Object.Destroy(_recorder.gameObject);
            }
            if (ConnectionManager.Instance != null)
                ConnectionManager.Instance.Disconnect();
            Time.captureFramerate = 0;
            Application.targetFrameRate = -1;
            base.TearDown();
        }

        private void OnNoise(NoiseEvent e) => _noises++;
        private void OnCompleted(TaskInstance t, IReadOnlyList<int> who) => _completions++;
        private void OnToast(string name, int points) { _toast = name; _toastPoints = points; }

        [UnityTest]
        public IEnumerator TestButtonReachAndPowerNap()
        {
            // Fixed 30 fps game clock AND ~30 fps real time: FishNet ticks on real time, so RPCs (E presses)
            // only get processed if real time passes too. Without the cap, batch frames take ~3 ms.
            Time.captureFramerate = Fps;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = Fps;
            SceneManager.LoadScene(SceneName, LoadSceneMode.Single);
            yield return Frames(2);

            _recorder = FrameRecorder.Create(Checkpoint1Tests.CaptureDir("Phase1"), FrameRecorder.CaptureSource.MainCamera, fps: 15f);
            _recorder.StartRecording();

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
            Assert.That(player, Is.Not.Null, "owned player should spawn");
            yield return Frames(5);

            Interactor interactor = Interactor.Local;
            PlayerPose pose = player.GetComponent<PlayerPose>();
            Assert.That(interactor, Is.Not.Null, "player prefab should have an Interactor");
            Assert.That(pose, Is.Not.Null, "player prefab should have a PlayerPose");
            TaskSystem.Instance.TaskCompleted += OnCompleted;

            // ================= P1.1 Test Button
            DebugInteractable button = Object.FindAnyObjectByType<DebugInteractable>();
            Assert.That(button, Is.Not.Null, "dev scene should have a Test Button");
            Teleport(player, button.transform.Find("StandPoint"));
            yield return AimDown(AimDownDegrees);
            yield return Frames(3);
            Assert.That(interactor.Focus, Is.SameAs(button), "looking at the Test Button should focus it");
            Assert.That(interactor.Focus.GetPrompt(interactor), Does.Contain("Test Button"));
            _recorder.Shot("01-test-button-prompt");

            PressAndRelease(_keyboard.eKey, queueEventOnly: true);
            yield return WaitUntilOrTimeout(() => button.Uses >= 1, 2f);
            Assert.That(button.Uses, Is.EqualTo(1), "pressing E should use the button once (validated on the host)");
            CharacterAnimator anim = player.GetComponentInChildren<CharacterAnimator>();
            yield return WaitUntilOrTimeout(() => CharacterLookTests.State(anim.Animator) == "Interact", 1f);
            Assert.That(CharacterLookTests.State(anim.Animator), Is.EqualTo("Interact"), "pressing plays the press animation (for everyone)");
            yield return Frames(5);
            _recorder.Shot("02-test-button-used");

            // Host rejects out-of-reach requests (e.g. a cheating or lagging client).
            Teleport(player, button.transform.Find("StandPoint"), extraBack: 6f);
            yield return Frames(2);
            Assert.That(interactor.ServerTryInteract(button.NetworkObject), Is.False, "host should reject a request from 6 m away");
            Assert.That(button.Uses, Is.EqualTo(1));

            // ================= P1.3/P1.4 Power Nap
            TaskStation fort = null;
            foreach (TaskStation s in Object.FindObjectsByType<TaskStation>())
            {
                if (s.Type == StationType.Closet)
                    fort = s;
            }
            Assert.That(fort, Is.Not.Null, "dev scene should have a closet nap spot");
            Teleport(player, fort.transform.Find("StandPoint"));
            yield return Frames(3);
            Assert.That(interactor.Focus, Is.SameAs(fort), "looking at the box fort should focus it");
            Assert.That(interactor.Focus.GetPrompt(interactor), Is.EqualTo("Power Nap"));

            PressAndRelease(_keyboard.vKey, queueEventOnly: true); // third person: show the pose on video
            yield return Frames(10);
            _recorder.Shot("03-nap-prompt");

            // Hold E for 4 s → half way.
            Press(_keyboard.eKey, queueEventOnly: true);
            yield return Frames(Fps * 4);
            Assert.That(interactor.IsHolding, Is.True);
            Assert.That(fort.Progress01, Is.InRange(0.42f, 0.55f), "4 s of an 8 s nap ≈ 50%");
            Assert.That(interactor.HoldProgress, Is.EqualTo(fort.Progress01).Within(0.02f), "HUD ring shows the synced progress");
            Assert.That(pose.Pose, Is.EqualTo(PoseType.Sleeping), "napping player lies down");
            Assert.That(CharacterLookTests.State(anim.Animator), Is.EqualTo("Nap"), "lying-down animation while napping");
            Assert.That(_noises, Is.GreaterThanOrEqualTo(1), "snoring should emit noise");
            _recorder.Shot("04-napping-half-way");
            _recorder.ShotFrom(ClosetCctv(fort), "04b-closet-cctv-napping");

            // Let go for 1 s: inside the 3 s grace, so progress is kept.
            Release(_keyboard.eKey, queueEventOnly: true);
            // The release reaches the host on the next network tick; measure from then.
            yield return WaitUntilOrTimeout(() => interactor.ServerHoldTarget == null, 2f);
            Assert.That(interactor.ServerHoldTarget, Is.Null, "host should see the release");
            float before = fort.Progress01;
            yield return Frames(Fps);
            Assert.That(pose.Pose, Is.EqualTo(PoseType.Normal), "stands up when interrupted");
            Assert.That(fort.Progress01, Is.EqualTo(before).Within(0.02f), "progress kept during the grace period");
            _recorder.Shot("05-interrupted-progress-kept");

            // Hold again until done.
            Press(_keyboard.eKey, queueEventOnly: true);
            for (int i = 0; i < Fps * 6 && _completions == 0; i++)
                yield return null;
            Assert.That(_completions, Is.EqualTo(1), "nap should complete");
            yield return Frames(8);
            Assert.That(_toast, Is.EqualTo("Power Nap"), "the napper gets a toast");
            Assert.That(_toastPoints, Is.EqualTo(10));
            Assert.That(pose.Pose, Is.EqualTo(PoseType.Normal), "wakes up when done");
            _recorder.Shot("06-nap-complete-toast");
            yield return WaitUntilOrTimeout(() => CharacterLookTests.State(anim.Animator) == "Celebrate", 2f);
            Assert.That(CharacterLookTests.State(anim.Animator), Is.EqualTo("Celebrate"), "finishing a task → little celebration");
            _recorder.ShotFrom(ClosetCctv(fort), "06b-closet-cctv-celebrating");

            // Still holding E: must not start (or complete) another nap until released.
            yield return Frames(Fps * 2);
            Assert.That(_completions, Is.EqualTo(1), "completion fires exactly once");
            Assert.That(fort.Progress01, Is.EqualTo(0f), "no new nap until E is released");
            Release(_keyboard.eKey, queueEventOnly: true);
            yield return Frames(10);
        }

        // ------------------------------------------------------------------ helpers

        private Camera _cctv;

        /// <summary>A disabled camera high in the closet corner, for screenshots of the napper's pose.</summary>
        private Camera ClosetCctv(TaskStation fort)
        {
            if (_cctv != null)
                return _cctv;
            var go = new GameObject("Test CCTV");
            _cctv = go.AddComponent<Camera>();
            _cctv.enabled = false;
            _cctv.fieldOfView = 70f;
            go.transform.position = fort.transform.position + new Vector3(-3.2f, 2.4f, 3.6f);
            go.transform.LookAt(fort.transform.Find("StandPoint").position + Vector3.up * 0.3f);
            return _cctv;
        }

        private static void Teleport(PlayerController player, Transform standPoint, float extraBack = 0f)
        {
            Assert.That(standPoint, Is.Not.Null, "StandPoint missing — rebuild the dev scene");
            var cc = player.GetComponent<CharacterController>();
            cc.enabled = false;
            Vector3 pos = standPoint.position - standPoint.forward * extraBack;
            player.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, standPoint.eulerAngles.y, 0f));
            cc.enabled = true;
        }

        private IEnumerator AimDown(float degrees)
        {
            float delta = degrees - _pitch;
            _pitch = degrees;
            Set(_mouse.delta, new Vector2(0f, -delta / MouseSensitivity), queueEventOnly: true);
            yield return Frames(2);
        }

        /// <summary>Wait for a network round trip (real-time timeout).</summary>
        private static IEnumerator WaitUntilOrTimeout(System.Func<bool> condition, float seconds)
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
