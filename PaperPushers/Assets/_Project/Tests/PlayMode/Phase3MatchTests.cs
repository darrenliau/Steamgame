using System.Collections;
using System.Linq;
using NUnit.Framework;
using PaperPushers.Diagnostics;
using PaperPushers.GameModes;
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
    /// Phase 3 on a host: team switch in the lobby → Start Shift → briefing (team + Slacker List) → shift clock
    /// ticks 09:00→17:00 → Power Nap scores for the team → off-list tasks refused → 17:00 results with winner
    /// and awards → Play Again → a second shift → results again. Records TestResults/Captures/Phase3.
    /// </summary>
    public class Phase3MatchTests : InputTestFixture
    {
        private const string SceneName = "Office_PaperclipCo";
        private const int Fps = 30;

        private Keyboard _keyboard;
        private Mouse _mouse;
        private FrameRecorder _recorder;
        private int _hours;
        private string _toast;

        public override void Setup()
        {
            base.Setup();
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _mouse = InputSystem.AddDevice<Mouse>();
            _keyboard.MakeCurrent();
            _mouse.MakeCurrent();
            TaskStation.LocalTaskCompleted += OnToast;
            AI.BossAI.DefaultPassive = true; // this test is about scoring; the Boss is Phase4BossTests
            GameModes.SlackOffMode.PoolOverride = new[] { "power_nap", "microwave_fish" }; // the tasks this test plays
        }

        public override void TearDown()
        {
            TaskStation.LocalTaskCompleted -= OnToast;
            AI.BossAI.DefaultPassive = false;
            GameModes.SlackOffMode.PoolOverride = null;
            if (MatchController.Instance != null)
                MatchController.Instance.HourChanged -= OnHour;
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
        private void OnHour(int hour) => _hours++;

        [UnityTest]
        public IEnumerator TwoFullShiftsWithTeamsScoringListsAndResults()
        {
            Time.captureFramerate = Fps;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = Fps;
            SceneManager.LoadScene(SceneName, LoadSceneMode.Single);
            yield return Frames(2);
            _recorder = FrameRecorder.Create(Checkpoint1Tests.CaptureDir("Phase3"), FrameRecorder.CaptureSource.MainCamera, fps: 10f);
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
            yield return Frames(10);

            MatchController match = MatchController.Instance;
            TeamManager teams = TeamManager.Instance;
            ScoreSystem scores = ScoreSystem.Instance;
            Assert.That(match, Is.Not.Null, "dev scene should have the Match object");
            Assert.That(match.Phase, Is.EqualTo(MatchPhase.Lobby));
            int me = player.OwnerId;
            Assert.That(teams.TeamOf(me), Is.EqualTo(TeamId.Accounts), "first player joins Accounts");
            CharacterAppearance look = player.GetComponentInChildren<CharacterAppearance>();
            Assert.That(look.Shirt, Is.EqualTo(TeamManager.AccountsColour), "team colour on the shirt");

            // ---- P3.2 lobby team switch (1v0 → 0v1 keeps teams within one) and back
            teams.RequestSwitch();
            yield return WaitFor(() => teams.TeamOf(me) == TeamId.Marketing, 2f);
            Assert.That(teams.TeamOf(me), Is.EqualTo(TeamId.Marketing), "switch team in the lobby");
            yield return Frames(3);
            Assert.That(look.Shirt, Is.EqualTo(TeamManager.MarketingColour), "shirt follows the team");
            teams.RequestSwitch();
            yield return WaitFor(() => teams.TeamOf(me) == TeamId.Accounts, 2f);

            // ---- P3.1 start shift 1 (24 s long) → briefing
            match.HourChanged += OnHour;
            Assert.That(match.ServerStartShift(24f), Is.True);
            yield return WaitFor(() => match.Phase == MatchPhase.Briefing, 1f);
            yield return WaitFor(() => SlackerLists.LocalActive, 2f);
            Assert.That(SlackerLists.LocalActive, Is.True, "Slacker List arrives at the briefing");
            Assert.That(SlackerLists.LocalTasks.Concat(SlackerLists.LocalContested), Does.Contain("power_nap"), "Power Nap is available to Accounts");
            yield return Frames(15);
            _recorder.Shot("01-briefing");

            // Off-list tasks are refused during a match (and fine in the lobby).
            SlackOffMode mode = (SlackOffMode)match.Mode;
            TaskDefinition notListed = TaskDefinition.Create("not_listed", "Not Listed", 5, true, default, PoseType.Normal, new TaskStep(StationType.Desk, 1f));
            Assert.That(mode.ServerCanStartTask(notListed, me), Is.False, "tasks off your Slacker List can't be started");

            yield return WaitFor(() => match.Phase == MatchPhase.Shift, 7f);
            Assert.That(match.Phase, Is.EqualTo(MatchPhase.Shift));
            Assert.That(match.ClockText, Is.EqualTo("09:00").Or.EqualTo("09:01").Or.EqualTo("09:02"));

            // ---- P3.3 Power Nap scores for Accounts during the shift
            TaskStation fort = Object.FindObjectsByType<TaskStation>().First(s => s.Type == StationType.Closet);
            Teleport(player, fort.transform.Find("StandPoint"));
            Set(_mouse.delta, new Vector2(0f, -320f), queueEventOnly: true);
            yield return Frames(4);
            Press(_keyboard.eKey, queueEventOnly: true);
            yield return WaitFor(() => _toast != null, 11f);
            Release(_keyboard.eKey, queueEventOnly: true);
            Assert.That(_toast, Is.EqualTo("Power Nap+10"), "nap toast shows the team points");
            Assert.That(scores.Score(TeamId.Accounts), Is.EqualTo(10), "Power Nap scores for Accounts");
            Assert.That(scores.Score(TeamId.Marketing), Is.EqualTo(0));
            yield return Frames(10);
            Teleport(player, GameObject.Find("Zone_Accounts").transform, flat: true);
            yield return Frames(15);
            _recorder.Shot("02-shift-hud-score");
            string midClock = match.ClockText;

            // ---- P3.1 clock runs to 17:00 → results
            yield return WaitFor(() => match.Phase == MatchPhase.Results, 26f);
            Assert.That(match.Phase, Is.EqualTo(MatchPhase.Results), "shift ends at 17:00");
            Assert.That(match.ClockText, Is.EqualTo("17:00"));
            Assert.That(_hours, Is.GreaterThanOrEqualTo(7), $"clock ticked through the hours (mid-shift it read {midClock})");
            Assert.That(match.Winner, Is.EqualTo(TeamId.Accounts), "most Slack Points wins");
            Assert.That(match.Awards.Any(a => a.Title == "Master Napper" && a.Winner != "—"), Is.True, "Master Napper awarded");
            yield return Frames(10);
            Assert.That(MatchHud.LastResults, Does.Contain("Accounts win"));
            _recorder.Shot("03-results");

            // ---- P3.5 play again → second full shift → results again
            match.ServerBackToLobby();
            yield return WaitFor(() => match.Phase == MatchPhase.Lobby, 1f);
            Assert.That(SlackerLists.LocalActive, Is.False, "lists cleared between matches");
            Assert.That(mode.ServerCanStartTask(notListed, me), Is.True, "free practice in the lobby");
            Assert.That(match.ServerStartShift(8f), Is.True, "start the next shift");
            yield return WaitFor(() => match.Phase == MatchPhase.Results, 20f);
            Assert.That(match.Phase, Is.EqualTo(MatchPhase.Results), "second shift reaches 17:00");
            Assert.That(match.ShiftNumber, Is.EqualTo(2));
            Assert.That(scores.Score(TeamId.Accounts), Is.EqualTo(0), "scores reset for the new shift");
            Assert.That(match.Winner, Is.EqualTo(TeamId.None), "0-0 is a draw");
            yield return Frames(10);
            _recorder.Shot("04-second-results");
        }

        private static void Teleport(PlayerController player, Transform target, bool flat = false)
        {
            var cc = player.GetComponent<CharacterController>();
            cc.enabled = false;
            Vector3 p = flat ? new Vector3(target.position.x, 0.08f, target.position.z - 2f) : target.position;
            player.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, flat ? 0f : target.eulerAngles.y, 0f));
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
