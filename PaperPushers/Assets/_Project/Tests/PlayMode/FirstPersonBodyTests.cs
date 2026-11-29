using System.Collections;
using System.Linq;
using NUnit.Framework;
using PaperPushers.Diagnostics;
using PaperPushers.Interaction;
using PaperPushers.Networking;
using PaperPushers.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace PaperPushers.Tests
{
    /// <summary>
    /// P7.3b first-person body with simulated input: CS-style viewmodel hands (overlay camera, own layer)
    /// that walk/sprint/carry/press, your own legs when looking down, head hidden only in first person,
    /// third person unchanged. Records TestResults/Captures/FirstPerson.
    /// </summary>
    public class FirstPersonBodyTests : InputTestFixture
    {
        private const string SceneName = "Office_PaperclipCo";
        private const int Fps = 30;

        private Keyboard _keyboard;
        private Mouse _mouse;
        private FrameRecorder _recorder;
        private float _pitch;

        public override void Setup()
        {
            base.Setup();
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _mouse = InputSystem.AddDevice<Mouse>();
            _keyboard.MakeCurrent();
            _mouse.MakeCurrent();
            FirstPersonView.ShowHands = true;
            FirstPersonView.BobIntensity = 1f;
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
            Application.targetFrameRate = -1;
            base.TearDown();
        }

        [UnityTest]
        public IEnumerator HandsAndLegsInFirstPerson()
        {
            Time.captureFramerate = Fps;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = Fps;
            SceneManager.LoadScene(SceneName, LoadSceneMode.Single);
            yield return Frames(2);
            _recorder = FrameRecorder.Create(Checkpoint1Tests.CaptureDir("FirstPerson"), FrameRecorder.CaptureSource.MainCamera, fps: 15f);
            _recorder.StartRecording();

            ConnectionManager cm = ConnectionManager.Instance;
            Assert.That(cm.HostLocal(), Is.True);
            PlayerController player = null;
            for (int i = 0; i < Fps * 5 && player == null; i++)
            {
                player = Object.FindObjectsByType<PlayerController>().FirstOrDefault(p => p.IsOwner);
                yield return null;
            }
            Assert.That(player, Is.Not.Null);
            FirstPersonView fpv = player.GetComponent<FirstPersonView>();
            Assert.That(fpv, Is.Not.Null, "player prefab should have a FirstPersonView");
            Teleport(player, new Vector3(2.5f, 0.08f, -8f), 0f);
            yield return Frames(20);

            // ---- Viewmodel hands + hidden head (first person)
            int armsLayer = LayerMask.NameToLayer(FirstPersonView.ArmsLayerName);
            Assert.That(armsLayer, Is.GreaterThanOrEqualTo(0), "FirstPersonArms layer exists");
            Assert.That(fpv.ViewmodelActive, Is.True, "hands show in first person");
            Assert.That(fpv.ViewmodelCamera.enabled, Is.True, "overlay camera draws the hands");
            Assert.That((player.PlayerCamera.cullingMask & (1 << armsLayer)) == 0, Is.True, "world camera doesn't draw the arms layer");
            Assert.That((fpv.ViewmodelCamera.cullingMask & (1 << armsLayer)) != 0, Is.True);
            Assert.That(fpv.HeadHidden, Is.True, "own head hidden in first person");
            Assert.That(fpv.HeadBone.lossyScale.magnitude, Is.LessThan(0.01f));
            Assert.That(player.GetComponentInChildren<CharacterAnimator>().Mirror, Is.Not.Null, "hands mirror the body's animation");
            AssertHandsInView(fpv);
            _recorder.Shot("01-idle-hands");

            // ---- Walk and sprint: hands swing
            Press(_keyboard.wKey, queueEventOnly: true);
            float maxBob = 0f;
            for (int i = 0; i < 20; i++)
            {
                yield return null;
                maxBob = Mathf.Max(maxBob, fpv.Bob.magnitude);
            }
            Assert.That(maxBob, Is.GreaterThan(0.004f), "hands bob while walking");
            AssertHandsInView(fpv);
            _recorder.Shot("02-walking-hands");
            Press(_keyboard.leftShiftKey, queueEventOnly: true);
            yield return Frames(20);
            AssertHandsInView(fpv);
            _recorder.Shot("03-sprinting-hands");
            Release(_keyboard.leftShiftKey, queueEventOnly: true);
            yield return Frames(5);

            // ---- Look down while walking: your own legs
            yield return Look(60f);
            yield return Frames(12);
            var bodyRenderer = player.GetComponentInChildren<CharacterAppearance>().ActiveVariant.body;
            Plane[] frustum = GeometryUtility.CalculateFrustumPlanes(player.PlayerCamera);
            Assert.That(GeometryUtility.TestPlanesAABB(frustum, bodyRenderer.bounds), Is.True, "looking down shows your body/legs");
            Assert.That(bodyRenderer.shadowCastingMode, Is.EqualTo(UnityEngine.Rendering.ShadowCastingMode.On), "body is drawn, not shadows-only");
            _recorder.Shot("04-looking-down-legs");
            Release(_keyboard.wKey, queueEventOnly: true);
            yield return Frames(10);
            _recorder.Shot("05-looking-down-standing");
            yield return Look(0f);

            // ---- Carry a fish: it sits in the viewmodel hands, on the arms layer
            ItemSpawner fridge = Object.FindObjectsByType<ItemSpawner>().First(s => s.ItemPrefab.DisplayName == "Fish");
            Transform fridgeStand = fridge.transform.Find("StandPoint");
            Teleport(player, fridgeStand.position, fridgeStand.eulerAngles.y);
            yield return Look(32f);
            yield return Frames(3);
            PressAndRelease(_keyboard.eKey, queueEventOnly: true);
            CarrySystem carry = player.GetComponent<CarrySystem>();
            yield return WaitFor(() => carry.IsCarrying, 2f);
            Assert.That(carry.IsCarrying, Is.True);
            yield return Look(5f);
            yield return Frames(15);
            Assert.That(carry.Held.gameObject.layer, Is.EqualTo(armsLayer), "your carried fish is drawn with your hands (no clipping)");
            Assert.That(Vector3.Distance(carry.Held.transform.position, fpv.ViewmodelHandSocket.position), Is.LessThan(0.05f), "fish sits between your on-screen hands");
            AssertHandsInView(fpv);
            Vector3 fishView = fpv.ViewmodelCamera.WorldToViewportPoint(carry.Held.transform.position);
            Assert.That(fishView.z, Is.GreaterThan(0.25f), "fish isn't pressed against the lens");
            _recorder.Shot("06-carrying-fish");
            PressAndRelease(_keyboard.qKey, queueEventOnly: true);
            yield return WaitFor(() => carry.Held == null, 2f);
            yield return Frames(10);

            // ---- Press the Test Button: hands do the press
            DebugInteractable button = Object.FindAnyObjectByType<DebugInteractable>();
            Transform buttonStand = button.transform.Find("StandPoint");
            Teleport(player, buttonStand.position, buttonStand.eulerAngles.y);
            yield return Look(32f);
            yield return Frames(3);
            PressAndRelease(_keyboard.eKey, queueEventOnly: true);
            yield return WaitFor(() => fpv.GesturePoke > 0f, 2f);
            float maxPoke = 0f;
            for (int i = 0; i < 12; i++)
            {
                yield return null;
                maxPoke = Mathf.Max(maxPoke, fpv.GesturePoke);            }
            Assert.That(maxPoke, Is.GreaterThan(0.3f), "viewmodel hands poke forward for the press");
            AssertHandsInView(fpv);
            _recorder.Shot("07-pressing-button");
            yield return Frames(30);

            // ---- Third person: whole character back, no viewmodel
            PressAndRelease(_keyboard.vKey, queueEventOnly: true);
            yield return Frames(5);
            Assert.That(fpv.ViewmodelActive, Is.False, "no viewmodel in third person");
            Assert.That(fpv.HeadHidden, Is.False, "head back in third person");
            Assert.That(fpv.HeadBone.lossyScale.magnitude, Is.GreaterThan(0.5f));
            _recorder.Shot("08-third-person-head-back");

            // ---- Settings: hands can be turned off
            PressAndRelease(_keyboard.vKey, queueEventOnly: true);
            FirstPersonView.ShowHands = false;
            yield return Frames(3);
            Assert.That(fpv.ViewmodelActive, Is.False, "Show hands = off");
            FirstPersonView.ShowHands = true;
            yield return Frames(3);
            Assert.That(fpv.ViewmodelActive, Is.True);
        }

        /// <summary>Both viewmodel hands on screen, in the lower part of the view, a sensible distance from the lens.</summary>
        private static void AssertHandsInView(FirstPersonView fpv)
        {
            Camera cam = fpv.ViewmodelCamera;
            int arms = LayerMask.NameToLayer(FirstPersonView.ArmsLayerName);
            foreach (string bone in new[] { "hand_l", "hand_r" })
            {
                Transform hand = cam.transform.parent.GetComponentsInChildren<Transform>(false)
                    .FirstOrDefault(t => t.name == bone && t.gameObject.layer == arms);
                Assert.That(hand, Is.Not.Null, bone);
                Vector3 v = cam.WorldToViewportPoint(hand.position);
                Assert.That(v.x, Is.InRange(0.05f, 0.95f), $"{bone} horizontally on screen ({v})");
                // The bone is the wrist; the fist extends above it, so wrist-on-screen = hand visible.
                Assert.That(v.y, Is.InRange(0f, 0.5f), $"{bone} in the lower half of the view ({v})");
                Assert.That(v.z, Is.InRange(0.2f, 0.7f), $"{bone} 20–70 cm from the eye ({v})");
            }
        }

        private IEnumerator Look(float pitchDegrees)
        {
            float delta = pitchDegrees - _pitch;
            _pitch = pitchDegrees;
            Set(_mouse.delta, new Vector2(0f, -delta / 0.1f), queueEventOnly: true);
            yield return Frames(2);
        }

        private static void Teleport(PlayerController player, Vector3 position, float yaw)
        {
            var cc = player.GetComponent<CharacterController>();
            cc.enabled = false;
            player.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            cc.enabled = true;
        }

        private static IEnumerator WaitFor(System.Func<bool> condition, float seconds)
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
