using System.Collections;
using System.Linq;
using NUnit.Framework;
using PaperPushers.AI;
using PaperPushers.Diagnostics;
using PaperPushers.GameModes;
using PaperPushers.Interaction;
using PaperPushers.Match;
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
    /// P7.1, hosted, during a shift with every task on the lists: Photocopy Your Face (flash), Steal the Stapler (only the
    /// other team's, into your own stash), Eat the Cake, Arcade on the Work PC (F alt-tabs into Look Busy), Sticky-Note
    /// Prank (only the rival's desk, notes appear), Sneak in Pizza (refuses one person) — each scores — and the Boss
    /// catches someone photocopying. Records TestResults/Captures/Phase7.
    /// </summary>
    public class Phase7TasksTests : InputTestFixture
    {
        private const string SceneName = "Office_PaperclipCo";
        private const int Fps = 30;

        private Keyboard _keyboard;
        private Mouse _mouse;
        private FrameRecorder _recorder;
        private string _toast;
        private int _caught;

        public override void Setup()
        {
            base.Setup();
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _mouse = InputSystem.AddDevice<Mouse>();
            _keyboard.MakeCurrent();
            _mouse.MakeCurrent();
            BossAI.DefaultPassive = true; // turned on for the catch at the end
            SlackOffMode.PoolOverride = null;
            SlackOffMode.ListSizeOverride = 8; // every task on both lists
            TaskStation.LocalTaskCompleted += OnToast;
            PenaltySystem.Caught += OnCaught;
        }

        public override void TearDown()
        {
            TaskStation.LocalTaskCompleted -= OnToast;
            PenaltySystem.Caught -= OnCaught;
            BossAI.DefaultPassive = false;
            SlackOffMode.ListSizeOverride = 0;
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
        private void OnCaught(CatchReport r) => _caught++;

        [UnityTest]
        public IEnumerator EveryNewTaskWorksScoresAndCanBeCaught()
        {
            Time.captureFramerate = Fps;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = Fps;
            SceneManager.LoadScene(SceneName, LoadSceneMode.Single);
            yield return Frames(2);
            _recorder = FrameRecorder.Create(Checkpoint1Tests.CaptureDir("Phase7"), FrameRecorder.CaptureSource.MainCamera, fps: 10f);
            _recorder.StartRecording();

            Assert.That(ConnectionManager.Instance.HostLocal(), Is.True);
            PlayerController player = null;
            for (int i = 0; i < Fps * 5 && player == null; i++)
            {
                player = Object.FindObjectsByType<PlayerController>().FirstOrDefault(p => p.IsOwner);
                yield return null;
            }
            Assert.That(player, Is.Not.Null);
            yield return Frames(10);
            MatchController match = MatchController.Instance;
            ScoreSystem scores = ScoreSystem.Instance;
            var interactor = player.GetComponent<Interactor>();
            var carry = player.GetComponent<CarrySystem>();
            Assert.That(TaskSystem.Instance.AvailableTasks.Count, Is.EqualTo(8), "eight forbidden tasks");

            Assert.That(match.ServerStartShift(600f), Is.True);
            yield return WaitFor(() => match.Phase == MatchPhase.Shift, 8f);
            Assert.That(match.Phase, Is.EqualTo(MatchPhase.Shift));
            int score = 0;

            // ---- Photocopy Your Face: sit on the copier → flash.
            TaskStation copier = Station(StationType.Copier);
            yield return DoTask(player, interactor, copier, "Photocopy Your Face", 15, 8f);
            score += 15;
            Assert.That(Object.FindObjectsByType<TimedEffect>().Any(e => e.name.StartsWith("CopierFlash")), Is.True, "the copier flashed");
            Assert.That(scores.Score(TeamId.Accounts), Is.EqualTo(score));
            Look(player, new Vector3(-8f, 1f, -13f), back: 2.5f);
            yield return Frames(2);
            _recorder.Shot("01-photocopy-flash");

            // ---- Steal the Stapler: your own doesn't count; Marketing's in your stash does.
            TaskStation stash = Stations(StationType.Stash).First(s => s.Owner == TeamId.Accounts);
            yield return WaitFor(() => Staplers().Count() >= 2, 5f);
            NetworkItem ours = Staplers().First(s => s.HomeTeam == TeamId.Accounts);
            NetworkItem theirs = Staplers().First(s => s.HomeTeam == TeamId.Marketing);
            Teleport(player, stash.transform.Find("StandPoint"));
            yield return Frames(3);
            Assert.That(carry.ServerTryPickUp(ours), Is.True);
            yield return Frames(3);
            Assert.That(stash.CanInteract(interactor), Is.False, "your own stapler doesn't count");
            Assert.That(stash.GetPrompt(interactor), Does.Contain("other team"));
            carry.ServerDrop();
            yield return Frames(5);
            Assert.That(carry.ServerTryPickUp(theirs), Is.True);
            yield return Frames(3);
            Assert.That(stash.CanInteract(interactor), Is.True);
            Assert.That(Stations(StationType.Stash).First(s => s.Owner == TeamId.Marketing).CanInteract(interactor), Is.False, "not their stash");
            yield return DoTask(player, interactor, stash, "Steal the Stapler", 25, 6f, teleport: false);
            score += 25;
            Assert.That(theirs == null || !theirs.IsSpawned, Is.True, "stapler stashed (used up)");
            Assert.That(scores.Score(TeamId.Accounts), Is.EqualTo(score));

            // ---- Eat the "DO NOT EAT" Cake (contested).
            Assert.That(SlackerLists.LocalContested, Does.Contain("eat_cake"), "the cake is contested");
            ItemSpawner cakeStand = Object.FindObjectsByType<ItemSpawner>().First(s => s.ItemPrefab.DisplayName == "Cake");
            Teleport(player, cakeStand.transform.Find("StandPoint"));
            yield return Frames(3);
            cakeStand.ServerInteract(interactor);
            yield return WaitFor(() => carry.IsCarrying, 2f);
            Assert.That(carry.Held.DisplayName, Is.EqualTo("Cake"));
            yield return DoTask(player, interactor, Station(StationType.CakeTable), "Eat the \"DO NOT EAT\" Cake", 20, 10f);
            score += 20;
            Assert.That(carry.IsCarrying, Is.False, "cake eaten");

            // ---- Arcade on the Work PC: hold E at the monitor; F alt-tabs into Look Busy.
            TaskStation pc = Stations(StationType.Desk).OrderBy(s => s.transform.position.x).First();
            Teleport(player, pc.transform.Find("StandPoint"));
            Set(_mouse.delta, new Vector2(0f, -300f), queueEventOnly: true); // look down at the screen
            yield return Frames(4);
            Press(_keyboard.eKey, queueEventOnly: true);
            yield return WaitFor(() => pc.Progress01 > 0.1f, 4f);
            Assert.That(interactor.IsHolding, Is.True, "playing the arcade game");
            _recorder.Shot("02-arcade");
            LookBusy busy = player.GetComponent<LookBusy>();
            Press(_keyboard.fKey, queueEventOnly: true);
            yield return WaitFor(() => busy.Active, 2f);
            Assert.That(busy.Active, Is.True, "F alt-tabs into Look Busy");
            Assert.That(interactor.IsHolding, Is.False, "stopped playing");
            float paused = pc.Progress01;
            yield return Frames(15);
            Assert.That(pc.Progress01, Is.LessThanOrEqualTo(paused + 0.01f), "no progress while looking busy");
            // One key per frame: each queued keyboard event carries the whole keyboard state.
            Release(_keyboard.fKey, queueEventOnly: true);
            yield return Frames(2);
            Release(_keyboard.eKey, queueEventOnly: true);
            yield return WaitFor(() => !busy.Active, 2f);
            Assert.That(busy.Active, Is.False,
                $"release F: back to work (holding={busy.Holding}, F={PlayerInputReader.LookBusyHeld}, pose={player.GetComponent<PlayerPose>().Pose})");
            Set(_mouse.delta, new Vector2(0f, 300f), queueEventOnly: true);
            yield return Frames(3);
            yield return DoTask(player, interactor, pc, "Arcade on the Work PC", 15, 12f, teleport: false);
            score += 15;

            // ---- Sticky-Note Prank: only the other team's desk.
            TaskStation ownDesk = Stations(StationType.PrankDesk).First(s => s.Owner == TeamId.Accounts);
            TaskStation rivalDesk = Stations(StationType.PrankDesk).First(s => s.Owner == TeamId.Marketing);
            Teleport(player, ownDesk.transform.Find("StandPoint"));
            yield return Frames(3);
            Assert.That(ownDesk.CanInteract(interactor), Is.False, "not your own desk");
            yield return DoTask(player, interactor, rivalDesk, "Sticky-Note Prank", 15, 10f);
            score += 15;
            Assert.That(Object.FindObjectsByType<TimedEffect>().Any(e => e.name.StartsWith("StickyNotes")), Is.True, "their desk is covered in notes");
            Look(player, rivalDesk.transform.position, back: 1.8f);
            yield return Frames(3);
            _recorder.Shot("03-sticky-notes");

            // ---- Sneak in Pizza: one person can't do it.
            yield return WaitFor(() => NetworkItem.All.Any(i => i != null && i.IsSpawned && i.IsHeavy), 30f);
            NetworkItem pizza = NetworkItem.All.First(i => i != null && i.IsSpawned && i.IsHeavy);
            TaskStation drop = Stations(StationType.PizzaDrop).First(s => s.Owner == TeamId.Accounts);
            Teleport(player, drop.transform.Find("StandPoint"));
            yield return Frames(3);
            carry.ServerTryPickUp(pizza);
            yield return Frames(3);
            interactor.ServerBeginHold(drop.NetworkObject);
            yield return Frames(45);
            Assert.That(drop.Progress01, Is.EqualTo(0f), "Sneak in Pizza needs two people");
            interactor.ServerEndHold();
            carry.ServerDrop();
            yield return Frames(5);
            Assert.That(scores.Score(TeamId.Accounts), Is.EqualTo(score), $"all five scored ({score})");

            // ---- The Boss catches someone photocopying their face: −15.
            BossAI boss = BossAI.Instance;
            boss.Passive = false;
            Teleport(player, copier.transform.Find("StandPoint"));
            yield return Frames(3);
            Assert.That(interactor.ServerBeginHold(copier.NetworkObject), Is.True);
            yield return WaitFor(() => copier.Progress01 > 0.05f, 2f);
            boss.ServerWarp(new Vector3(-8f, 0f, -7.5f), 180f, holdSeconds: 1.5f);
            yield return WaitFor(() => _caught == 1, 8f);
            Assert.That(_caught, Is.EqualTo(1), "caught at the copier");
            Assert.That(scores.Score(TeamId.Accounts), Is.EqualTo(score - 15), "lost the task's 15 points");
            yield return Frames(6);
            _recorder.Shot("04-caught-photocopying");
        }

        // ------------------------------------------------------------------ helpers

        private IEnumerator DoTask(PlayerController player, Interactor interactor, TaskStation station, string name, int points, float seconds, bool teleport = true)
        {
            if (teleport)
            {
                Teleport(player, station.transform.Find("StandPoint"));
                yield return Frames(3);
            }
            _toast = null;
            Assert.That(interactor.ServerBeginHold(station.NetworkObject), Is.True, $"start {name}");
            yield return WaitFor(() => _toast != null, seconds);
            interactor.ServerEndHold();
            Assert.That(_toast, Is.EqualTo($"{name}+{points}"), $"{name} completes and scores");
            yield return Frames(3);
        }

        private static TaskStation Station(StationType type) => Stations(type).First();
        private static System.Collections.Generic.IEnumerable<TaskStation> Stations(StationType type) =>
            Object.FindObjectsByType<TaskStation>().Where(s => s.Type == type);
        private static System.Collections.Generic.IEnumerable<NetworkItem> Staplers() =>
            NetworkItem.All.Where(i => i != null && i.IsSpawned && i.DisplayName == "Red Stapler");

        /// <summary>Third-person-ish framing: stand back from a point and face it.</summary>
        private static void Look(PlayerController player, Vector3 at, float back)
        {
            Vector3 from = at + new Vector3(0f, 0f, -back);
            from.y = 0.08f;
            Teleport(player, from, 0f);
        }

        private static void Teleport(PlayerController player, Transform target) => Teleport(player, target.position, target.eulerAngles.y);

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
