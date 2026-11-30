using System.Collections;
using System.Linq;
using NUnit.Framework;
using PaperPushers.AI;
using PaperPushers.Audio;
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
    /// P7.3, hosted: footsteps while walking, the 09:00 bell, snoring / copier / microwave ding heard through the noise
    /// relay, a chime when a task is done, the Boss's whistle and a sting + camera shake when you're caught, a fanfare
    /// and confetti at 17:00, and a name tag plate that fits the name. Records TestResults/Captures/Feedback.
    /// </summary>
    public class Phase7FeedbackTests : InputTestFixture
    {
        private const string SceneName = "Office_PaperclipCo";
        private const int Fps = 30;

        private Keyboard _keyboard;
        private FrameRecorder _recorder;

        public override void Setup()
        {
            base.Setup();
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _keyboard.MakeCurrent();
            BossAI.DefaultPassive = true;
            SlackOffMode.ListSizeOverride = 8;
        }

        public override void TearDown()
        {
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

        [UnityTest]
        public IEnumerator EveryTaskAndCatchHasFeedback()
        {
            Time.captureFramerate = Fps;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = Fps;
            SceneManager.LoadScene(SceneName, LoadSceneMode.Single);
            yield return Frames(2);
            _recorder = FrameRecorder.Create(Checkpoint1Tests.CaptureDir("Feedback"), FrameRecorder.CaptureSource.MainCamera, fps: 10f);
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
            var interactor = player.GetComponent<Interactor>();

            // ---- Footsteps (walk along the clear strip in front of reception).
            var cc0 = player.GetComponent<CharacterController>();
            cc0.enabled = false;
            player.transform.SetPositionAndRotation(new Vector3(-2f, 0.08f, -10f), Quaternion.Euler(0f, 270f, 0f));
            cc0.enabled = true;
            yield return Frames(3);
            int steps = Sfx.PlayCount(SfxId.Footstep);
            Press(_keyboard.wKey, queueEventOnly: true);
            yield return Frames(45);
            Release(_keyboard.wKey, queueEventOnly: true);
            Assert.That(Sfx.PlayCount(SfxId.Footstep), Is.GreaterThan(steps + 1), "footsteps while walking");

            // ---- Name tag plate fits the name.
            NameTagPlate plate = player.GetComponentInChildren<NameTagPlate>(true);
            Assert.That(plate, Is.Not.Null, "name tags have a backing plate");
            TextMesh tag = plate.GetComponent<TextMesh>();
            tag.gameObject.SetActive(true); // your own tag is hidden from you; show it to measure
            tag.text = "Al";
            yield return Frames(3);
            float shortWidth = plate.PlateSize.x;
            tag.text = "Bartholomew the Third";
            yield return Frames(3);
            Assert.That(plate.PlateSize.x, Is.GreaterThan(shortWidth * 2f), "plate grows with the name");

            // ---- 09:00 bell.
            int bells = Sfx.PlayCount(SfxId.ShiftBell);
            MatchController match = MatchController.Instance;
            Assert.That(match.ServerStartShift(30f), Is.True);
            yield return WaitFor(() => match.Phase == MatchPhase.Shift, 20f); // 5 game-seconds of briefing; slow machines need longer
            yield return Frames(3);
            Assert.That(Sfx.PlayCount(SfxId.ShiftBell), Is.GreaterThan(bells),
                $"the 09:00 bell (phase={match.Phase}, server={match.IsServerInitialized}, matches={Object.FindObjectsByType<MatchController>().Length}, " +
                $"same={ReferenceEquals(match, Object.FindAnyObjectByType<MatchController>())}, feedback={Object.FindObjectsByType<GameFeedback>().Length})");

            // ---- Noises reach every client as sounds.
            int snores = Sfx.PlayCount(SfxId.Snore), dings = Sfx.PlayCount(SfxId.MicrowaveDing);
            NoiseSystem.Emit(new Vector3(-16f, 0.4f, -12f), 0.4f, NoiseType.Snore, -1);
            NoiseSystem.Emit(new Vector3(19f, 1f, -9f), 0.35f, NoiseType.Ding, -1);
            yield return WaitFor(() => Sfx.PlayCount(SfxId.Snore) > snores && Sfx.PlayCount(SfxId.MicrowaveDing) > dings, 2f);
            Assert.That(Sfx.PlayCount(SfxId.Snore), Is.GreaterThan(snores), "snoring is heard");
            Assert.That(Sfx.PlayCount(SfxId.MicrowaveDing), Is.GreaterThan(dings), "the microwave dings");

            // ---- A task: the copier sounds and a chime when it's done.
            int copier = Sfx.PlayCount(SfxId.Copier), chimes = Sfx.PlayCount(SfxId.TaskComplete);
            TaskStation copierStation = Object.FindObjectsByType<TaskStation>().First(s => s.Type == StationType.Copier);
            Teleport(player, copierStation.transform.Find("StandPoint"));
            yield return Frames(3);
            Assert.That(interactor.ServerBeginHold(copierStation.NetworkObject), Is.True);
            yield return WaitFor(() => Sfx.PlayCount(SfxId.TaskComplete) > chimes, 8f);
            interactor.ServerEndHold();
            Assert.That(Sfx.PlayCount(SfxId.Copier), Is.GreaterThan(copier), "the copier whirrs and flashes");
            Assert.That(Sfx.PlayCount(SfxId.TaskComplete), Is.GreaterThan(chimes), "a chime when the task is done");

            // ---- Caught: whistle, sting, camera shake.
            int whistles = Sfx.PlayCount(SfxId.BossWhistle), stings = Sfx.PlayCount(SfxId.Caught);
            BossAI boss = BossAI.Instance;
            boss.Passive = false;
            yield return Frames(3);
            Assert.That(interactor.ServerBeginHold(copierStation.NetworkObject), Is.True);
            boss.ServerWarp(new Vector3(-8f, 0f, -7.5f), 180f, holdSeconds: 1.5f);
            yield return WaitFor(() => Sfx.PlayCount(SfxId.Caught) > stings, 8f);
            Assert.That(Sfx.PlayCount(SfxId.BossWhistle), Is.GreaterThan(whistles), "the Boss whistles when he spots you");
            Assert.That(Sfx.PlayCount(SfxId.Caught), Is.GreaterThan(stings), "a sting when you're caught");
            Assert.That(CameraShake.Active, Is.True, "your camera shakes");
            _recorder.Shot("01-caught-shake");
            boss.Passive = true;

            // ---- 17:00: fanfare + confetti.
            int fanfares = Sfx.PlayCount(SfxId.Fanfare), bursts = GameFeedback.ConfettiBursts;
            match.ServerEndShift();
            yield return WaitFor(() => match.Phase == MatchPhase.Results, 3f);
            yield return Frames(20);
            Assert.That(Sfx.PlayCount(SfxId.Fanfare), Is.GreaterThan(fanfares), "fanfare at clock-out");
            Assert.That(GameFeedback.ConfettiBursts, Is.GreaterThan(bursts), "confetti");
            Assert.That(Object.FindObjectsByType<ParticleSystem>().Any(p => p.name.StartsWith("Confetti") && p.particleCount > 0), Is.True, "confetti flying");
            _recorder.Shot("02-results-confetti");
        }

        private static void Teleport(PlayerController player, Transform target)
        {
            var cc = player.GetComponent<CharacterController>();
            cc.enabled = false;
            player.transform.SetPositionAndRotation(target.position, Quaternion.Euler(0f, target.eulerAngles.y, 0f));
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
