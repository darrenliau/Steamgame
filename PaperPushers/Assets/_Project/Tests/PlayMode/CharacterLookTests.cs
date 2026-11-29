using System.Collections;
using NUnit.Framework;
using PaperPushers.AI;
using PaperPushers.Diagnostics;
using PaperPushers.Player;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace PaperPushers.Tests
{
    /// <summary>
    /// Visual check of the human characters (no networking): a lineup of workers doing different actions
    /// and the Boss stand-in on his route. Asserts the Animator reaches the right state for each action and
    /// records TestResults/Captures/Characters (screenshots + video) for a human to look at.
    /// </summary>
    public class CharacterLookTests
    {
        private const string SceneName = "Office_PaperclipCo";
        private const string PlayerPrefabPath = "Assets/_Project/Prefabs/Player.prefab";

        private static readonly Color[] Shirts =
        {
            new Color(0.95f, 0.45f, 0.40f), new Color(0.40f, 0.65f, 0.95f), new Color(0.55f, 0.85f, 0.45f),
            new Color(0.98f, 0.80f, 0.35f), new Color(0.75f, 0.55f, 0.95f), new Color(0.35f, 0.85f, 0.80f),
        };

        private FrameRecorder _recorder;

        [TearDown]
        public void TearDown()
        {
            if (_recorder != null)
            {
                _recorder.StopRecording();
                Object.Destroy(_recorder.gameObject);
            }
            Time.captureFramerate = 0;
        }

        [UnityTest]
        public IEnumerator WorkersAndBossLookHumanAndAnimate()
        {
            Time.captureFramerate = 30;
            SceneManager.LoadScene(SceneName, LoadSceneMode.Single);
            yield return null;
            yield return null;

#if UNITY_EDITOR
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
#else
            GameObject prefab = null;
#endif
            Assert.That(prefab, Is.Not.Null);

            // Gallery camera replaces the overview camera.
            Camera overview = Camera.main;
            overview.gameObject.SetActive(false);
            var camGo = new GameObject("Gallery Camera") { tag = "MainCamera" };
            Camera cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 50f;
            camGo.transform.position = new Vector3(0f, 1.5f, -5.3f);
            camGo.transform.LookAt(new Vector3(0f, 1.0f, -10f));

            _recorder = FrameRecorder.Create(Checkpoint1Tests.CaptureDir("Characters"), FrameRecorder.CaptureSource.MainCamera, fps: 15f);
            _recorder.StartRecording();

            // Six workers in a row facing the camera. Only the visual part of the Player prefab is copied:
            // FishNet deactivates network objects that are instantiated but never spawned.
            GameObject visual = prefab.transform.Find("Visual/HumanVisual").gameObject;
            var workers = new Animator[6];
            for (int i = 0; i < workers.Length; i++)
            {
                GameObject w = Object.Instantiate(visual, new Vector3(-3.75f + i * 1.5f, 0f, -10f), Quaternion.identity);
                w.GetComponentInChildren<CharacterAppearance>(true).Apply(i, Shirts[i]);
                w.GetComponentInChildren<CharacterAnimator>(true).enabled = false; // we drive the Animator directly here
                workers[i] = w.GetComponentInChildren<Animator>();
                Assert.That(workers[i], Is.Not.Null, $"worker {i} should have an active Animator");
                Assert.That(workers[i].isHuman, Is.True, "humanoid avatar");
            }
            yield return Frames(20);
            _recorder.Shot("01-workers-idle");

            // Different actions side by side.
            workers[0].SetFloat(CharacterAnimator.SpeedId, 0f);
            workers[1].SetFloat(CharacterAnimator.SpeedId, 1.5f);
            workers[2].SetFloat(CharacterAnimator.SpeedId, 3.8f);
            workers[3].SetFloat(CharacterAnimator.SpeedId, 6.5f);
            workers[4].SetInteger(CharacterAnimator.PoseId, (int)PoseType.Sleeping);
            workers[5].SetTrigger(CharacterAnimator.InteractId);
            yield return Frames(12);
            Assert.That(State(workers[5]), Is.EqualTo("Interact"), "press → Interact animation");
            yield return Frames(30);
            Assert.That(State(workers[0]), Is.EqualTo("Locomotion"));
            Assert.That(State(workers[4]), Is.EqualTo("Nap"), "Sleeping pose → lying down");
            _recorder.Shot("02-idle-walk-jog-sprint-nap-press");

            workers[5].SetTrigger(CharacterAnimator.CelebrateId);
            workers[4].SetInteger(CharacterAnimator.PoseId, (int)PoseType.Normal);
            // The press animation (2 s) finishes first, then the celebration starts.
            for (int f = 0; f < 60 && State(workers[5]) != "Celebrate"; f++)
                yield return null;
            Assert.That(State(workers[5]), Is.EqualTo("Celebrate"), "task done → celebrate");
            yield return Frames(12);
            _recorder.Shot("03-celebrate-and-getting-up");

            for (int i = 0; i < workers.Length; i++)
                workers[i].SetInteger(CharacterAnimator.PoseId, (int)(i % 2 == 0 ? PoseType.Sitting : PoseType.Talking));
            yield return Frames(30);
            _recorder.Shot("04-sitting-and-talking");

            // ---- The Boss: follow him with the camera through patrol / lecture / point.
            BossStandIn boss = Object.FindAnyObjectByType<BossStandIn>();
            Assert.That(boss, Is.Not.Null, "dev scene should have the Boss stand-in");
            Animator bossAnim = boss.GetComponentInChildren<Animator>();
            bool sawPatrol = false, sawLecture = false, sawPoint = false;
            for (int f = 0; f < 30 * 30 && !(sawPatrol && sawLecture && sawPoint); f++)
            {
                Vector3 b = boss.transform.position;
                camGo.transform.position = b + boss.transform.forward * 3.2f + Vector3.up * 1.7f + boss.transform.right * 0.8f;
                camGo.transform.LookAt(b + Vector3.up * 1.2f);
                string state = State(bossAnim);
                if (!sawPatrol && boss.Activity == "Patrolling" && state == "Locomotion" && f > 20)
                {
                    sawPatrol = true;
                    _recorder.Shot("05-boss-patrolling");
                }
                if (!sawLecture && state == "Talking")
                {
                    sawLecture = true;
                    yield return Frames(15);
                    _recorder.Shot("06-boss-lecturing");
                }
                if (!sawPoint && state == "Point")
                {
                    sawPoint = true;
                    yield return Frames(6);
                    _recorder.Shot("07-boss-pointing");
                }
                yield return null;
            }
            Assert.That(sawPatrol, Is.True, "Boss should walk his route");
            Assert.That(sawLecture, Is.True, "Boss should stop and lecture");
            Assert.That(sawPoint, Is.True, "Boss should point");
        }

        internal static string State(Animator a)
        {
            AnimatorStateInfo info = a.GetCurrentAnimatorStateInfo(0);
            foreach (string s in new[] { "Locomotion", "Airborne", "Land", "Nap", "Working", "Kneeling", "Sitting", "Talking", "Interact", "Celebrate", "Point" })
            {
                if (info.IsName(s))
                    return s;
            }
            return $"?{info.shortNameHash} (controller={a.runtimeAnimatorController?.name}, init={a.isInitialized}, active={a.isActiveAndEnabled})";
        }

        private static IEnumerator Frames(int count)
        {
            for (int i = 0; i < count; i++)
                yield return null;
        }
    }
}
