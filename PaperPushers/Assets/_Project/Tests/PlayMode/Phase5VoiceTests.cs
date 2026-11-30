using System.Collections;
using System.Linq;
using NUnit.Framework;
using PaperPushers.Diagnostics;
using PaperPushers.Interaction;
using PaperPushers.Networking;
using PaperPushers.Player;
using PaperPushers.UI;
using PaperPushers.Voice;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace PaperPushers.Tests
{
    /// <summary>
    /// Phase 5, hosted: push-to-talk sends voice packets that the host relays (P5.1, with a test tone instead of Steam);
    /// a speaker's voice is quieter with distance, muffled through a wall, and 2D on the PA or a phone call (P5.2/P5.3);
    /// the PA and desk phones mark you on air. Cross-window hearing is the Checkpoint 2 bot run.
    /// Records TestResults/Captures/Phase5.
    /// </summary>
    public class Phase5VoiceTests : InputTestFixture
    {
        private const string SceneName = "Office_PaperclipCo";
        private const int Fps = 30;

        private Keyboard _keyboard;
        private FrameRecorder _recorder;
        private ushort _seq;

        public override void Setup()
        {
            base.Setup();
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _keyboard.MakeCurrent();
            VoiceSettings.PushToTalkKey = KeyCode.T;
            VoiceSettings.OpenMic = false;
            VoiceSettings.Volume = 1f;
            VoiceChat.SourceOverride = () => new ToneVoiceSource();
        }

        public override void TearDown()
        {
            VoiceChat.SourceOverride = null;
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
        public IEnumerator TalkRelayPositionalVoicePaAndPhones()
        {
            Time.captureFramerate = Fps;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = Fps;
            SceneManager.LoadScene(SceneName, LoadSceneMode.Single);
            yield return Frames(2);
            _recorder = FrameRecorder.Create(Checkpoint1Tests.CaptureDir("Phase5"), FrameRecorder.CaptureSource.MainCamera, fps: 10f);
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
            VoiceChat me = player.GetComponent<VoiceChat>();
            Assert.That(me, Is.Not.Null, "Player prefab has VoiceChat");
            Assert.That(VoiceChat.Local, Is.SameAs(me));
            Assert.That(me.HasVoice, Is.True, "test tone stands in for the Steam microphone");
            var interactor = player.GetComponent<Interactor>();

            // ---- P5.1 push-to-talk → packets → host relay.
            PressAndRelease(_keyboard.vKey, queueEventOnly: true); // third person: see the speaking icon
            yield return Frames(3);
            Teleport(player, new Vector3(-3f, 0.08f, -8f), 0f);
            Press(_keyboard.tKey, queueEventOnly: true);
            yield return WaitFor(() => me.Transmitting, 1f);
            Assert.That(me.Transmitting, Is.True, "holding T transmits");
            float start = Time.realtimeSinceStartup;
            yield return WaitFor(() => me.PacketsSent >= 40, 3f);
            float seconds = Time.realtimeSinceStartup - start;
            Assert.That(me.PacketsSent, Is.GreaterThanOrEqualTo(40), $"~50 packets/s (sent {me.PacketsSent} in {seconds:F1} s)");
            Assert.That(me.PacketsRelayed, Is.GreaterThanOrEqualTo(me.PacketsSent - 5), "the host relays them to the others");
            Assert.That(VoiceHud.Shown, Does.Contain("TALKING"));
            Assert.That(me.Playback.Speaking, Is.True, "speaking icon over your head");
            _recorder.Shot("01-talking");
            Release(_keyboard.tKey, queueEventOnly: true);
            yield return WaitFor(() => !me.Transmitting, 1f);
            Assert.That(me.Transmitting, Is.False, "release T: stop");
            int sent = me.PacketsSent;
            yield return Frames(15);
            Assert.That(me.PacketsSent, Is.EqualTo(sent), "nothing sent while not talking");

            // ---- P5.2 positional playback, with a stand-in speaker (a second window isn't possible here).
            PressAndRelease(_keyboard.vKey, queueEventOnly: true); // back to first person (listener at the eyes)
            yield return Frames(3);
            Teleport(player, new Vector3(-6f, 0.08f, -8f), 0f);
            yield return Frames(3);
            GameObject speakerGo = new GameObject("FakeSpeaker");
            AudioSource source = speakerGo.AddComponent<AudioSource>();
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.maxDistance = VoiceRules.MaxDistance;
            AudioLowPassFilter lowPass = speakerGo.AddComponent<AudioLowPassFilter>();
            VoicePlayback speaker = speakerGo.AddComponent<VoicePlayback>();
            Transform listener = VoicePlayback.Listener();
            Assert.That(listener, Is.Not.Null, "your camera's AudioListener");

            speakerGo.transform.position = listener.position + new Vector3(0f, 0f, 3f);
            yield return Feed(speaker, 10);
            Assert.That(speaker.PacketsReceived, Is.EqualTo(10));
            Assert.That(speaker.SamplesDecoded, Is.EqualTo(10 * 320), "every packet decoded into the jitter buffer");
            Assert.That(speaker.Buffer.SampleRate, Is.EqualTo(VoicePacket.MuLawSampleRate));
            Assert.That(source.isPlaying, Is.True, "streaming clip playing");
            Assert.That(speaker.Route, Is.EqualTo(VoiceRoute.Positional));
            Assert.That(speaker.Muffled, Is.False, "nothing in between");
            Assert.That(speaker.Gain, Is.EqualTo(VoiceRules.DistanceGain(3f)).Within(0.05f));
            float near = speaker.Gain;

            speakerGo.transform.position = listener.position + new Vector3(0f, 0f, 12f);
            yield return Feed(speaker, 8);
            Assert.That(speaker.Gain, Is.LessThan(near * 0.5f), "quieter further away");

            // Through the meeting-room wall (open plan → inside the meeting room).
            Teleport(player, new Vector3(9f, 0.08f, 3.5f), 0f);
            yield return Frames(3);
            speakerGo.transform.position = new Vector3(17f, 1.7f, 8f); // the line crosses the wall at x≈11.7 (door is 12–14)
            yield return Feed(speaker, 10);
            Assert.That(speaker.Muffled, Is.True, "a wall in between muffles them");
            Assert.That(lowPass.cutoffFrequency, Is.EqualTo(VoiceRules.MuffledCutoffHz));
            Assert.That(speaker.Gain, Is.LessThan(VoiceRules.DistanceGain(speaker.DistanceToListener) * 0.6f));

            // PA and phone calls ignore distance and walls.
            speaker.SpeakerOnPa = true;
            yield return Feed(speaker, 3);
            Assert.That(speaker.Route, Is.EqualTo(VoiceRoute.Broadcast));
            Assert.That(speaker.Gain, Is.EqualTo(1f));
            Assert.That(source.spatialBlend, Is.EqualTo(0f), "2D");
            speaker.SpeakerOnPa = false;
            speaker.SpeakerLine = 1;
            speaker.ListenerLine = 1;
            yield return Feed(speaker, 3);
            Assert.That(speaker.Route, Is.EqualTo(VoiceRoute.Phone));
            Assert.That(speaker.Gain, Is.EqualTo(1f));
            Object.Destroy(speakerGo);

            // ---- P5.3 PA microphone: on air while held.
            PaMicrophone pa = Object.FindAnyObjectByType<PaMicrophone>();
            Teleport(player, pa.transform.Find("StandPoint"));
            yield return Frames(3);
            Assert.That(interactor.ServerBeginHold(pa.NetworkObject), Is.True, "pick up the PA mic");
            yield return WaitFor(() => me.OnPa, 1f);
            Assert.That(me.OnPa, Is.True);
            yield return Frames(3);
            Assert.That(VoiceHud.Shown, Does.Contain("ON THE PA"));
            PressAndRelease(_keyboard.vKey, queueEventOnly: true);
            yield return Frames(10);
            _recorder.Shot("02-on-the-pa");
            interactor.ServerEndHold();
            yield return WaitFor(() => !me.OnPa, 1f);
            Assert.That(me.OnPa, Is.False);

            // ---- P5.3 desk phone: you're on the line while holding it.
            DeskPhone phone = Object.FindObjectsByType<DeskPhone>().First(p => p.name == "DeskPhone_Meeting");
            Teleport(player, phone.transform.Find("StandPoint"));
            yield return Frames(3);
            Assert.That(interactor.ServerBeginHold(phone.NetworkObject), Is.True, "pick up the phone");
            yield return WaitFor(() => me.Line == 1, 1f);
            Assert.That(me.Line, Is.EqualTo(1));
            Assert.That(phone.Holder, Is.EqualTo(player.OwnerId));
            Assert.That(phone.Connected, Is.False, "nobody at the other end yet");
            yield return Frames(3);
            Assert.That(VoiceHud.Shown, Does.Contain("ON THE PHONE"));
            _recorder.Shot("03-on-the-phone");
            interactor.ServerEndHold();
            yield return WaitFor(() => me.Line == 0, 1f);
            Assert.That(phone.Holder, Is.EqualTo(-1));
        }

        /// <summary>Feed a few 20 ms tone packets (one per frame).</summary>
        private IEnumerator Feed(VoicePlayback speaker, int packets)
        {
            var samples = new float[320];
            var encoded = new byte[320];
            for (int p = 0; p < packets; p++)
            {
                for (int i = 0; i < 320; i++)
                    samples[i] = 0.3f * Mathf.Sin(2f * Mathf.PI * 440f * (_seq * 320 + i) / 16000f);
                VoicePacket.EncodeMuLaw(samples, 320, encoded);
                speaker.Feed(VoicePacket.Write(VoiceCodec.MuLaw16k, _seq == 0, _seq, encoded, 320));
                _seq++;
                yield return null;
            }
            yield return null; // let LateUpdate route / check walls
            yield return new WaitForSecondsRealtime(0.25f); // wall check runs at 5 Hz
            yield return null;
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
