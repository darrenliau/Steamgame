using System.Collections;
using System.Collections.Generic;
using System.Linq;
using FishNet.Object;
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
    /// Phase 2 on a host with simulated input: fridge → fish in hands (carry pose) → drop (Q) → physics;
    /// host rules (one holder per item, heavy pizza needs two and drops when carriers pull apart — the second
    /// carrier is an ownerless player spawned by the test); Microwave Fish end to end (fish used up →
    /// 10 s microwaving → toast + stink zone + smell). Records TestResults/Captures/Phase2.
    /// </summary>
    public class Phase2CarryTests : InputTestFixture
    {
        private const string SceneName = "Office_PaperclipCo";
        private const int Fps = 30;
        private const float AimDownDegrees = 32f;

        private Keyboard _keyboard;
        private Mouse _mouse;
        private FrameRecorder _recorder;
        private float _pitch;
        private string _toast;
        private int _smells;
        private readonly List<GameObject> _cleanup = new List<GameObject>();

        public override void Setup()
        {
            base.Setup();
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _mouse = InputSystem.AddDevice<Mouse>();
            _keyboard.MakeCurrent();
            _mouse.MakeCurrent();
            TaskStation.LocalTaskCompleted += OnToast;
            NoiseSystem.NoiseEmitted += OnNoise;
        }

        public override void TearDown()
        {
            TaskStation.LocalTaskCompleted -= OnToast;
            NoiseSystem.NoiseEmitted -= OnNoise;
            foreach (GameObject go in _cleanup)
            {
                if (go != null)
                    Object.Destroy(go);
            }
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

        private void OnToast(string name, int points) => _toast = $"{name}+{points}";
        private void OnNoise(NoiseEvent e)
        {
            if (e.Type == NoiseType.Smell)
                _smells++;
        }

        [UnityTest]
        public IEnumerator CarryDropHeavyAndMicrowaveFish()
        {
            Time.captureFramerate = Fps;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = Fps; // FishNet ticks on real time; keep it in step with game time
            SceneManager.LoadScene(SceneName, LoadSceneMode.Single);
            yield return Frames(2);
            _recorder = FrameRecorder.Create(Checkpoint1Tests.CaptureDir("Phase2"), FrameRecorder.CaptureSource.MainCamera, fps: 15f);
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
            CarrySystem carry = player.GetComponent<CarrySystem>();
            Interactor interactor = Interactor.Local;
            CharacterAnimator anim = player.GetComponentInChildren<CharacterAnimator>();
            Assert.That(carry, Is.Not.Null, "player should have a CarrySystem");
            yield return Frames(70); // let the pizza delivery (2 s after start) and stapler appear

            // ---- P2.2: items exist and show their flags
            NetworkItem stapler = Item("Red Stapler");
            Assert.That(stapler, Is.Not.Null, "the red stapler should be on a desk from the start");
            Assert.That(stapler.GetComponentInChildren<TextMesh>().text, Does.Contain("CONTRABAND"));
            NetworkItem pizza = Item("Pizza Box");
            Assert.That(pizza, Is.Not.Null, "a pizza should be delivered to reception");
            Assert.That(pizza.GetComponentInChildren<TextMesh>().text, Does.Contain("HEAVY"));

            // ---- P2.1: fridge → fish in hands
            ItemSpawner fridge = Object.FindObjectsByType<ItemSpawner>().First(s => s.ItemPrefab.DisplayName == "Fish");
            Teleport(player, fridge.transform.Find("StandPoint"));
            yield return AimDown(AimDownDegrees);
            yield return Frames(3);
            Assert.That(interactor.Focus, Is.SameAs(fridge), "looking at the fridge");
            Assert.That(interactor.Focus.GetPrompt(interactor), Is.EqualTo("Take Fish"));
            PressAndRelease(_keyboard.eKey, queueEventOnly: true);
            yield return WaitFor(() => carry.IsCarrying, 2f);
            Assert.That(carry.IsCarrying, Is.True, "E at the fridge puts a fish in your hands");
            NetworkItem fish = carry.Held;
            Assert.That(fish.DisplayName, Is.EqualTo("Fish"));
            Assert.That(fish.GetComponentInChildren<TextMesh>(true).text, Does.Contain("SMELLY"));
            Assert.That(fish.GetComponentInChildren<TextMesh>(true).gameObject.activeSelf, Is.False, "label hidden while carried (it would fill your view)");
            yield return WaitFor(() => anim.CarryWeight > 0.99f, 1f);
            Assert.That(anim.CarryWeight, Is.GreaterThan(0.99f), "carry pose (arms out) while carrying");

            PressAndRelease(_keyboard.vKey, queueEventOnly: true); // third person for the video
            yield return Frames(15);
            _recorder.Shot("01-carrying-fish");

            // ---- P2.1: Q drops it; host physics lands it on the floor
            PressAndRelease(_keyboard.qKey, queueEventOnly: true);
            yield return WaitFor(() => carry.Held == null, 2f);
            Assert.That(carry.Held, Is.Null, "Q drops the item");
            Assert.That(anim.CarryWeight, Is.LessThan(1f));
            yield return Frames(Fps * 2);
            Assert.That(fish.HolderCount, Is.EqualTo(0));
            Assert.That(fish.transform.position.y, Is.LessThan(0.4f), "dropped fish falls to the floor");
            _recorder.Shot("02-fish-dropped");

            // ---- Host rules with a second (ownerless) carrier
            CarrySystem other = SpawnDummyCarrier(player.transform.position + player.transform.right * 1.2f);
            yield return Frames(5);
            Assert.That(carry.ServerTryPickUp(fish), Is.True, "pick the fish back up");
            Assert.That(other.ServerTryPickUp(fish), Is.False, "two players can't grab the same item");
            carry.ServerDrop();
            yield return Frames(5);

            // Stand at the pizza (holding a corner from across the office lets go automatically).
            ItemSpawner delivery = Object.FindObjectsByType<ItemSpawner>().First(s => s.ItemPrefab.DisplayName == "Pizza Box");
            Teleport(player, delivery.transform.Find("StandPointA"));
            yield return Frames(3);
            Assert.That(carry.ServerTryPickUp(pizza), Is.True, "grab one side of the pizza");
            yield return Frames(3);
            Assert.That(pizza.IsLifted, Is.False, "one person can't lift the heavy pizza");
            Assert.That(carry.IsCarrying, Is.False);
            MoveDummy(other, delivery.transform.Find("StandPointB").position);
            yield return Frames(2);
            Assert.That(other.ServerTryPickUp(pizza), Is.True, "second person grabs the other side");
            yield return Frames(3);
            Assert.That(pizza.IsLifted, Is.True, "two people lift the heavy pizza");
            Assert.That(carry.SpeedMultiplier, Is.EqualTo(CarryRules.HeavySpeedMultiplier), "heavy load slows you down");
            Assert.That(carry.CanSprint, Is.False);
            MoveDummy(other, player.transform.position + player.transform.right * 6f);
            yield return Frames(5);
            Assert.That(pizza.HolderCount, Is.EqualTo(0), "pulling apart drops the pizza");
            Assert.That(carry.Held, Is.Null);
            Assert.That(other.Held, Is.Null);

            // ---- P2.3: Microwave Fish end to end
            Teleport(player, fridge.transform.Find("StandPoint"));
            yield return Frames(3);
            PressAndRelease(_keyboard.eKey, queueEventOnly: true);
            yield return WaitFor(() => carry.IsCarrying, 2f);
            Assert.That(carry.IsCarrying, Is.True, "take another fish");
            NetworkItem fishForMicrowave = carry.Held;

            TaskStation microwave = Object.FindObjectsByType<TaskStation>().First(s => s.Type == StationType.Microwave);
            Teleport(player, microwave.transform.Find("StandPoint"));
            yield return Frames(5);
            Assert.That(interactor.Focus, Is.SameAs(microwave), "looking at the microwave");
            Assert.That(microwave.CanInteract(interactor), Is.True, "holding a fish: can use the microwave");
            Press(_keyboard.eKey, queueEventOnly: true);
            yield return Frames(Fps);
            _recorder.Shot("03-putting-fish-in-microwave");
            yield return WaitFor(() => fishForMicrowave == null || !fishForMicrowave.IsSpawned, 4f);
            Release(_keyboard.eKey, queueEventOnly: true);
            Assert.That(fishForMicrowave == null || !fishForMicrowave.IsSpawned, Is.True, "the fish goes into the microwave (used up)");
            Assert.That(carry.Held, Is.Null);
            yield return Frames(5);
            Assert.That(microwave.IsBusy, Is.True, "microwaving runs by itself");
            Assert.That(microwave.CanInteract(interactor), Is.False);
            Assert.That(microwave.GetPrompt(interactor), Does.Contain("in progress"));
            _recorder.ShotFrom(BreakRoomCctv(microwave), "04-microwaving");

            yield return WaitFor(() => _toast != null, 13f);
            Assert.That(_toast, Is.EqualTo("Microwave Fish+15"), "toast when the microwave finishes");
            Assert.That(Object.FindAnyObjectByType<StinkZone>(), Is.Not.Null, "a stink zone appears");
            yield return WaitFor(() => _smells > 0, 4f);
            Assert.That(_smells, Is.GreaterThan(0), "the stink emits smell noise for the Boss");
            yield return Frames(20);
            _recorder.ShotFrom(BreakRoomCctv(microwave), "05-stink-cloud");
            _recorder.Shot("06-stink-cloud-player-view");
        }

        // ------------------------------------------------------------------ helpers

        private static NetworkItem Item(string name) =>
            NetworkItem.All.FirstOrDefault(i => i != null && i.IsSpawned && i.DisplayName == name);

        /// <summary>Spawn an ownerless player (server-side only) to act as a second carrier.</summary>
        private CarrySystem SpawnDummyCarrier(Vector3 position)
        {
            ConnectionManager cm = ConnectionManager.Instance;
#if UNITY_EDITOR
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<NetworkObject>("Assets/_Project/Prefabs/Player.prefab");
#else
            NetworkObject prefab = null;
#endif
            NetworkObject dummy = Object.Instantiate(prefab, position, Quaternion.identity);
            cm.NetworkManager.ServerManager.Spawn(dummy);
            _cleanup.Add(dummy.gameObject);
            return dummy.GetComponent<CarrySystem>();
        }

        private static void MoveDummy(CarrySystem dummy, Vector3 position)
        {
            var cc = dummy.GetComponent<CharacterController>();
            cc.enabled = false;
            dummy.transform.position = new Vector3(position.x, 0.08f, position.z);
            cc.enabled = true;
        }

        private static void Teleport(PlayerController player, Transform standPoint)
        {
            Assert.That(standPoint, Is.Not.Null, "StandPoint missing — rebuild the dev scene");
            var cc = player.GetComponent<CharacterController>();
            cc.enabled = false;
            player.transform.SetPositionAndRotation(standPoint.position, Quaternion.Euler(0f, standPoint.eulerAngles.y, 0f));
            cc.enabled = true;
        }

        private IEnumerator AimDown(float degrees)
        {
            float delta = degrees - _pitch;
            _pitch = degrees;
            Set(_mouse.delta, new Vector2(0f, -delta / 0.1f), queueEventOnly: true);
            yield return Frames(2);
        }

        private Camera _cctv;
        private Camera BreakRoomCctv(TaskStation microwave)
        {
            if (_cctv != null)
                return _cctv;
            var go = new GameObject("Test CCTV");
            _cleanup.Add(go);
            _cctv = go.AddComponent<Camera>();
            _cctv.enabled = false;
            _cctv.fieldOfView = 65f;
            go.transform.position = microwave.transform.position + new Vector3(-5f, 1.7f, 3f);
            go.transform.LookAt(microwave.transform.position + new Vector3(-1f, 0f, 0f));
            return _cctv;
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
