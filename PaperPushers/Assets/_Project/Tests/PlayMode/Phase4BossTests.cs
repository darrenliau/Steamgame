using System.Collections;
using System.Linq;
using NUnit.Framework;
using PaperPushers.AI;
using PaperPushers.Diagnostics;
using PaperPushers.Interaction;
using PaperPushers.Match;
using PaperPushers.Networking;
using PaperPushers.Player;
using PaperPushers.Tasks;
using PaperPushers.UI;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace PaperPushers.Tests
{
    /// <summary>
    /// Phase 4, the Boss, hosted for real: desk in the lobby → NavMesh patrol in the shift (P4.1); hears noise at the
    /// expected ranges (P4.2); sees contraband / a forbidden nap, fills his meter, confronts and catches — points lost,
    /// warning, task reset, banner — and the third warning means the HR meeting (P4.3); Look Busy makes him walk away
    /// and he catches you when you stop (P4.4); fire alarm and a false snitch tip (P4.5).
    /// Records TestResults/Captures/Phase4.
    /// </summary>
    public class Phase4BossTests : InputTestFixture
    {
        private const string SceneName = "Office_PaperclipCo";
        private const int Fps = 30;

        private Keyboard _keyboard;
        private Mouse _mouse;
        private FrameRecorder _recorder;
        private int _caught;
        private CatchReport _last;

        public override void Setup()
        {
            base.Setup();
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _mouse = InputSystem.AddDevice<Mouse>();
            _keyboard.MakeCurrent();
            _mouse.MakeCurrent();
            BossAI.DefaultPassive = false;
            GameModes.SlackOffMode.PoolOverride = new[] { "power_nap", "microwave_fish" }; // napping must be on the list
            PenaltySystem.Caught += OnCaught;
        }

        public override void TearDown()
        {
            PenaltySystem.Caught -= OnCaught;
            GameModes.SlackOffMode.PoolOverride = null;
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

        private void OnCaught(CatchReport r)
        {
            _caught++;
            _last = r;
        }

        [UnityTest]
        public IEnumerator BossPatrolsHearsSeesCatchesAndCanBeFooled()
        {
            Time.captureFramerate = Fps;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = Fps;
            SceneManager.LoadScene(SceneName, LoadSceneMode.Single);
            yield return Frames(2);
            _recorder = FrameRecorder.Create(Checkpoint1Tests.CaptureDir("Phase4"), FrameRecorder.CaptureSource.MainCamera, fps: 10f);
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
            PressAndRelease(_keyboard.vKey, queueEventOnly: true); // third person: see yourself and the Boss
            yield return Frames(3);

            BossAI boss = BossAI.Instance;
            MatchController match = MatchController.Instance;
            ScoreSystem scores = ScoreSystem.Instance;
            Assert.That(boss, Is.Not.Null, "dev scene should have the networked Boss");
            Assert.That(PenaltySystem.Instance, Is.Not.Null, "Match object should have the PenaltySystem");
            var discipline = player.GetComponent<PlayerDiscipline>();
            var busy = player.GetComponent<LookBusy>();
            var carry = player.GetComponent<CarrySystem>();
            var interactor = player.GetComponent<Interactor>();
            Assert.That(discipline, Is.Not.Null);
            Assert.That(busy, Is.Not.Null);
            Assert.That(boss.Agent.isOnNavMesh, Is.True, "Boss stands on the baked NavMesh");
            BossOverheadView overhead = boss.GetComponentInChildren<BossOverheadView>();

            // ---- P4.1 lobby: at his desk.
            Assert.That(boss.State, Is.EqualTo(BossState.Idle));
            Vector3 home = GameObject.Find("BossHome").transform.position;
            yield return WaitFor(() => BossRules.Near(boss.transform.position, home, 1f), 5f);
            // From outside his door (inside his office is forbidden once the shift starts).
            Teleport(player, new Vector3(-13f, 0.08f, 5f), Yaw(new Vector3(-13f, 0f, 5f), home));
            yield return Frames(15);
            _recorder.Shot("01-boss-at-his-desk");

            // ---- P4.1 shift: patrols his route on the NavMesh.
            Assert.That(match.ServerStartShift(600f), Is.True);
            yield return WaitFor(() => match.Phase == MatchPhase.Shift, 8f);
            yield return WaitFor(() => boss.State == BossState.Patrol, 2f);
            Assert.That(boss.State, Is.EqualTo(BossState.Patrol), "patrols during the shift");
            Vector3 start = boss.transform.position;
            yield return WaitFor(() => boss.Brain.WaypointIndex >= 1, 20f);
            Assert.That(boss.Brain.WaypointIndex, Is.GreaterThanOrEqualTo(1), "reached his first waypoint and moved on");
            Assert.That(Vector3.Distance(start, boss.transform.position), Is.GreaterThan(3f), "he walked");
            Teleport(player, new Vector3(-6f, 0.08f, -7f), Yaw(new Vector3(-6f, 0f, -7f), boss.transform.position));
            yield return Frames(10);
            _recorder.Shot("02-boss-patrolling");

            // ---- P4.2 hearing: far + walls → ignored; across the open plan → goes to look.
            boss.ServerWarp(new Vector3(13f, 0f, 9f), 0f);
            yield return Frames(2);
            NoiseSystem.Emit(new Vector3(-16.2f, 0.4f, -12.3f), 0.4f, NoiseType.Snore, -1);
            Assert.That(boss.LastHeard, Is.LessThan(boss.Profile.investigateThreshold), "snoring in the closet isn't heard from the meeting room");
            Assert.That(boss.State, Is.EqualTo(BossState.Patrol));
            boss.ServerWarp(new Vector3(-6f, 0f, -1.5f), 180f);
            yield return Frames(2);
            var crash = new Vector3(0f, 0.5f, -9.5f);
            NoiseSystem.Emit(crash, 0.4f, NoiseType.Crash, -1);
            Assert.That(boss.LastHeard, Is.GreaterThanOrEqualTo(boss.Profile.investigateThreshold), $"a noise ~10 m away in the open is heard ({boss.LastHeard:F2})");
            yield return Frames(2);
            Assert.That(boss.State, Is.EqualTo(BossState.Investigate), "goes to look");
            Assert.That(BossRules.Near(boss.Brain.Destination, crash, 0.5f), Is.True);
            yield return Frames(20);
            Assert.That(overhead.Icon, Is.EqualTo("?"), "? over his head while investigating");
            _recorder.Shot("03-boss-heard-something");

            // ---- P4.3 vision: holding contraband in front of him → meter fills → confront → caught.
            scores.ServerAward(TeamId.Accounts, 30, match.ShiftSeconds);
            ItemSpawner fridge = Object.FindObjectsByType<ItemSpawner>().First(s => s.ItemPrefab.DisplayName == "Fish");
            Teleport(player, fridge.transform.Find("StandPoint"));
            yield return Frames(3);
            fridge.ServerInteract(interactor);
            yield return WaitFor(() => carry.IsCarrying, 2f);
            Assert.That(carry.IsCarrying, Is.True);
            NetworkItem fish = carry.Held;

            var spot = new Vector3(-6f, 0.08f, -9f);
            Teleport(player, spot, 0f);
            boss.ServerWarp(new Vector3(-6f, 0f, -4f), 180f, holdSeconds: 3f);
            yield return WaitFor(() => boss.Suspicion > 0.3f, 3f);
            Assert.That(boss.Suspicion, Is.GreaterThan(0.3f), "meter fills when he sees the fish");
            yield return Frames(3);
            Assert.That(overhead.MeterVisible, Is.True, "suspicion meter shows over his head");
            _recorder.Shot("04-suspicion-rising");
            yield return WaitFor(() => boss.State == BossState.Confront, 4f);
            Assert.That(boss.State, Is.EqualTo(BossState.Confront));
            Assert.That(boss.TargetClientId, Is.EqualTo(player.OwnerId));
            yield return Frames(3);
            Assert.That(overhead.Icon, Is.EqualTo("!"));
            _recorder.Shot("05-boss-confronts");

            yield return WaitFor(() => _caught == 1, 8f);
            Assert.That(_caught, Is.EqualTo(1), "caught holding the fish");
            Assert.That(_last.Reason, Does.Contain("Fish"));
            Assert.That(_last.PointsLost, Is.EqualTo(boss.Profile.defaultPenaltyPoints), "contraband costs the default penalty");
            Assert.That(_last.Warnings, Is.EqualTo(1));
            Assert.That(_last.SentToHr, Is.False);
            Assert.That(scores.Score(TeamId.Accounts), Is.EqualTo(30 - boss.Profile.defaultPenaltyPoints));
            Assert.That(scores.Warnings(TeamId.Accounts), Is.EqualTo(1));
            yield return Frames(3);
            Assert.That(carry.IsCarrying, Is.False, "fish confiscated");
            Assert.That(fish == null || !fish.IsSpawned, Is.True);
            Assert.That(discipline.Warnings, Is.EqualTo(1));
            Assert.That(discipline.Locked, Is.True, "frozen while being told off");
            Assert.That(boss.State, Is.EqualTo(BossState.Lecture));
            Assert.That(BossAlertsHud.LastBanner, Does.Contain("SEE ME IN MY OFFICE"));
            Vector3 before = player.transform.position;
            Press(_keyboard.wKey, queueEventOnly: true);
            yield return Frames(10);
            Release(_keyboard.wKey, queueEventOnly: true);
            Assert.That(Vector3.Distance(before, player.transform.position), Is.LessThan(0.05f), "can't walk away mid-lecture");
            _recorder.Shot("06-caught-see-me-in-my-office");

            // ---- P4.3 a forbidden task: napping in the closet → caught, nap reset, the task's points lost.
            yield return WaitFor(() => !discipline.ServerImmune, 15f);
            TaskStation fort = Object.FindObjectsByType<TaskStation>().First(s => s.Type == StationType.Closet);
            Teleport(player, fort.transform.Find("StandPoint"));
            yield return Frames(3);
            Assert.That(interactor.ServerBeginHold(fort.NetworkObject), Is.True, "start a Power Nap");
            yield return WaitFor(() => fort.Progress01 > 0.05f, 3f);
            Assert.That(player.GetComponent<PlayerPose>().Pose, Is.EqualTo(PoseType.Sleeping));
            boss.ServerWarp(new Vector3(-17.25f, 0f, -9f), 180f, holdSeconds: 2f);
            yield return WaitFor(() => _caught == 2, 8f);
            Assert.That(_caught, Is.EqualTo(2), "caught napping");
            Assert.That(_last.Reason, Is.EqualTo("Power Nap"));
            Assert.That(_last.PointsLost, Is.EqualTo(10), "loses the nap's points");
            Assert.That(_last.Warnings, Is.EqualTo(2));
            Assert.That(scores.Score(TeamId.Accounts), Is.EqualTo(30 - boss.Profile.defaultPenaltyPoints - 10));
            yield return Frames(5);
            Assert.That(fort.Progress01, Is.EqualTo(0f), "half-finished nap is reset");
            Assert.That(interactor.ServerHoldTarget, Is.Null);
            Teleport(player, new Vector3(-17.5f, 0.08f, -12.8f), Yaw(new Vector3(-17.5f, 0f, -12.8f), boss.transform.position));
            yield return Frames(6);
            _recorder.Shot("07-caught-napping");

            // ---- P4.4 Look Busy: he walks away; stop, and he catches you (3rd warning → HR meeting).
            yield return WaitFor(() => !discipline.ServerImmune, 15f);
            Teleport(player, fridge.transform.Find("StandPoint"));
            yield return Frames(3);
            fridge.ServerInteract(interactor);
            yield return WaitFor(() => carry.IsCarrying, 2f);
            fish = carry.Held;
            var desk = new Vector3(-8f, 0.08f, -5.1f);
            Teleport(player, desk, 180f);
            boss.ServerWarp(new Vector3(-8f, 0f, -10.5f), 0f, holdSeconds: 4f);
            yield return WaitFor(() => boss.State == BossState.Confront, 4f);
            Assert.That(boss.State, Is.EqualTo(BossState.Confront), "spots the fish");
            carry.ServerDrop();
            yield return Frames(2);
            Assert.That(busy.CanLookBusyHere, Is.True, "at a desk, hands empty");
            Press(_keyboard.fKey, queueEventOnly: true);
            yield return WaitFor(() => busy.Active, 2f);
            Assert.That(busy.Active, Is.True, "holding F at a desk: Looking Busy");
            yield return WaitFor(() => boss.State != BossState.Confront, 2f);
            Assert.That(boss.State, Is.Not.EqualTo(BossState.Confront), "he leaves busy workers alone");
            before = player.transform.position;
            Press(_keyboard.wKey, queueEventOnly: true);
            yield return Frames(30);
            Release(_keyboard.wKey, queueEventOnly: true);
            Assert.That(Vector3.Distance(before, player.transform.position), Is.LessThan(0.05f), "can't move while looking busy");
            Assert.That(_caught, Is.EqualTo(2), "not caught while busy");
            Teleport(player, desk, 180f);
            yield return Frames(6);
            _recorder.Shot("08-looking-busy");

            Release(_keyboard.fKey, queueEventOnly: true);
            yield return WaitFor(() => !busy.Active, 2f);
            Assert.That(busy.Active, Is.False);
            Assert.That(fish != null && carry.ServerTryPickUp(fish), Is.True, "pick the fish back up");
            boss.ServerWarp(new Vector3(-8f, 0f, -10.5f), 0f, holdSeconds: 2f);
            yield return WaitFor(() => _caught == 3, 10f);
            Assert.That(_caught, Is.EqualTo(3), "caught again once you stop looking busy");
            Assert.That(_last.SentToHr, Is.True, "third warning → HR meeting");
            Assert.That(_last.Warnings, Is.EqualTo(3));
            yield return WaitFor(() => discipline.InHr, 2f);
            Transform hrSpot = GameObject.Find("HrMeetingSpot").transform;
            yield return WaitFor(() => Vector3.Distance(player.transform.position, hrSpot.position) < 1f, 2f);
            Assert.That(Vector3.Distance(player.transform.position, hrSpot.position), Is.LessThan(1f), "sent to the Boss's office");
            Assert.That(discipline.InHr && discipline.Locked, Is.True);
            Assert.That(discipline.LockSecondsLeft, Is.GreaterThan(boss.Profile.hrSeconds - 3f));
            Assert.That(discipline.Warnings, Is.EqualTo(0), "warnings reset after HR");
            Assert.That(BossAlertsHud.LastBanner, Does.Contain("HR"));
            yield return Frames(6);
            _recorder.Shot("09-hr-meeting");
            discipline.ServerResetWarnings(); // end the meeting early (test only)
            yield return Frames(3);

            // ---- P4.5 distract: the fire alarm pulls him to the entrance; cooldown.
            BossDistractor alarm = Object.FindObjectsByType<BossDistractor>().First(d => d.name == "FireAlarm");
            Teleport(player, alarm.transform.Find("StandPoint"));
            yield return WaitFor(() => boss.State != BossState.Lecture, 5f); // can't distract him mid-lecture
            Assert.That(interactor.ServerTryInteract(alarm.NetworkObject), Is.True, "pull the fire alarm");
            yield return WaitFor(() => BossAlertsHud.LastBanner.Contains("FIRE ALARM"), 2f);
            Assert.That(boss.State, Is.EqualTo(BossState.Distracted));
            Assert.That(BossRules.Near(boss.Brain.Destination, GameObject.Find("FireAssemblyPoint").transform.position, 0.5f), Is.True);
            Assert.That(BossAlertsHud.LastBanner, Does.Contain("FIRE ALARM"), "everyone hears the alarm");
            Assert.That(interactor.ServerTryInteract(alarm.NetworkObject), Is.False, "on cooldown");
            Teleport(player, new Vector3(-3f, 0.08f, -9f), Yaw(new Vector3(-3f, 0f, -9f), boss.transform.position));
            yield return Frames(20);
            _recorder.Shot("10-fire-alarm");

            // ---- P4.5 snitch: nobody on the other team is slacking → false tip, your team gets the warning.
            SnitchPhone phone = Object.FindObjectsByType<SnitchPhone>().First(p => p.name == "Phone_Accounts");
            Teleport(player, phone.transform.Find("StandPoint"));
            yield return Frames(3);
            int teamWarnings = scores.Warnings(TeamId.Accounts);
            Assert.That(interactor.ServerTryInteract(phone.NetworkObject), Is.True, "use the office phone");
            yield return WaitFor(() => BossAlertsHud.LastBanner.Contains("False tip"), 2f);
            Assert.That(scores.Warnings(TeamId.Accounts), Is.EqualTo(teamWarnings + 1), "false tip: your team gets a warning");
            Assert.That(discipline.Warnings, Is.EqualTo(1));
            Assert.That(BossAlertsHud.LastBanner, Does.Contain("False tip"));
            Assert.That(interactor.ServerTryInteract(phone.NetworkObject), Is.False, "snitch cooldown");
            yield return Frames(6);
            _recorder.Shot("11-false-tip");
        }

        private static float Yaw(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        }

        private static void Teleport(PlayerController player, Transform target) =>
            Teleport(player, target.position, target.eulerAngles.y);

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
