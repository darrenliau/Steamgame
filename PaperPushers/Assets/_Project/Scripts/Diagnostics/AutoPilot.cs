using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PaperPushers.Interaction;
using PaperPushers.Networking;
using PaperPushers.Player;
using PaperPushers.Tasks;
using UnityEngine;

namespace PaperPushers.Diagnostics
{
    /// <summary>
    /// Command-line test pilot for builds, used by Tools/run-checkpoint2.ps1. Does nothing unless launched with
    /// -autohost or -autojoin. Options:
    ///   -autohost                   host a local (Tugboat) game
    ///   -autojoin &lt;address&gt;        join a local game (retries until connected)
    ///   -bot &lt;circle-left|circle-right|none&gt;  walk in a circle (default none)
    ///   -playername &lt;name&gt;         name shown on your name tag
    ///   -capture &lt;dir&gt;            record the window (frames + screenshots) into dir
    ///   -buttonAt &lt;seconds&gt;        go to the Test Button and press E once
    ///   -napAt &lt;seconds&gt;           go to the closet nap spot and hold E (third-person view) …
    ///   -napFor &lt;seconds&gt;          … for this long (default 10)
    ///   -leaveAfter &lt;seconds&gt;      Leave the game this long after start
    ///   -quitAfter &lt;seconds&gt;       quit the app this long after start
    /// Prints "[AutoPilot] STATUS ..." once a second, and "[AutoPilot] EVENT ..." on milestones.
    /// Scripted moves teleport the bot to a station's "StandPoint" child (no navigation needed).
    /// </summary>
    public class AutoPilot : MonoBehaviour, IPlayerInputSource
    {
        private const float StatusInterval = 1f;
        private const float TurnDegreesPerSecond = 60f;
        private const float MouseSensitivity = 0.1f; // PlayerController default: degrees per pixel
        private const float JumpEvery = 5f;
        private const float AimDownDegrees = 32f;

        private enum Role { Host, Client }
        private enum Script { None, Button, Nap }

        private Role _role;
        private string _address;
        private int _turnSign;
        private float _leaveAfter;
        private float _quitAfter;
        private float _buttonAt;
        private float _napAt;
        private float _napFor;
        private FrameRecorder _recorder;

        private float _startTime;
        private float _nextStatus;
        private float _connectedAt = -1f;
        private float _sawTwoPlayersAt = -1f;
        private float _lostPeerAt = -1f;
        private bool _left;
        private bool _jumpThisFrame;
        private float _nextJump;
        private readonly HashSet<string> _shotsTaken = new HashSet<string>();

        // Scripted actions
        private Script _script;
        private float _scriptStarted;
        private bool _buttonDone;
        private bool _napDone;
        private bool _pressThisFrame;
        private bool _holdInteract;
        private bool _toggleViewThisFrame;
        private float _pitch;          // what we've told the controller so far
        private float _pitchTarget;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            bool host = LaunchArgs.Has("-autohost");
            string join = LaunchArgs.Get("-autojoin");
            if (!host && join == null)
                return;

            var go = new GameObject("AutoPilot");
            DontDestroyOnLoad(go);
            AutoPilot pilot = go.AddComponent<AutoPilot>();
            pilot._role = host ? Role.Host : Role.Client;
            pilot._address = join ?? "localhost";
        }

        private void Awake()
        {
            string bot = (LaunchArgs.Get("-bot") ?? "none").ToLowerInvariant();
            _turnSign = bot == "circle-left" ? -1 : bot == "circle-right" ? 1 : 0;
            _leaveAfter = LaunchArgs.GetFloat("-leaveAfter", -1f);
            _quitAfter = LaunchArgs.GetFloat("-quitAfter", -1f);
            _buttonAt = LaunchArgs.GetFloat("-buttonAt", -1f);
            _napAt = LaunchArgs.GetFloat("-napAt", -1f);
            _napFor = LaunchArgs.GetFloat("-napFor", 10f);

            string capture = LaunchArgs.Get("-capture");
            if (!string.IsNullOrEmpty(capture))
                _recorder = FrameRecorder.Create(capture, FrameRecorder.CaptureSource.Screen, Screen.width, Screen.height, 15f);

            if (_turnSign != 0 || _buttonAt >= 0f || _napAt >= 0f)
                PlayerInputReader.Override = this;

            TaskStation.LocalTaskCompleted += OnLocalTaskCompleted;
        }

        private IEnumerator Start()
        {
            _startTime = Time.time;
            _nextJump = _startTime + JumpEvery;
            LogEvent($"start role={_role} bot={_turnSign} buttonAt={_buttonAt} napAt={_napAt} leaveAfter={_leaveAfter} quitAfter={_quitAfter}");
            _recorder?.StartRecording();

            while (ConnectionManager.Instance == null)
                yield return null;
            ConnectionManager cm = ConnectionManager.Instance;

            if (TaskSystem.Instance != null)
                TaskSystem.Instance.TaskCompleted += OnServerTaskCompleted;

            if (_role == Role.Host)
            {
                if (!cm.HostLocal())
                    LogEvent("host-failed");
                yield break;
            }

            // Client: the host may still be starting, so keep trying for a while.
            float giveUp = Time.time + 20f;
            while (Time.time < giveUp && !cm.IsClientConnected && !_left)
            {
                if (!cm.IsBusy)
                    cm.JoinLocal(_address);
                float wait = Time.time + 2f;
                while (Time.time < wait && !cm.IsClientConnected)
                    yield return null;
            }
            if (!cm.IsClientConnected)
                LogEvent("join-failed");
        }

        private void Update()
        {
            ConnectionManager cm = ConnectionManager.Instance;
            float t = Time.time - _startTime;
            _jumpThisFrame = false;
            _pressThisFrame = false;
            _toggleViewThisFrame = false;

            if (cm != null && cm.IsClientConnected && _connectedAt < 0f)
            {
                _connectedAt = Time.time;
                LogEvent("connected");
            }

            List<PlayerController> players = Players(out PlayerController self);
            if (players.Count >= 2 && _sawTwoPlayersAt < 0f)
            {
                _sawTwoPlayersAt = Time.time;
                LogEvent("sees-two-players");
            }
            if (_sawTwoPlayersAt >= 0f && players.Count == 1 && _lostPeerAt < 0f && !_left)
            {
                _lostPeerAt = Time.time;
                LogEvent("peer-left");
            }

            // Screenshots at milestones (each once).
            if (_connectedAt >= 0f && Time.time - _connectedAt > 2f)
                ShotOnce(_role == Role.Host ? "1-host-spawned" : "1-client-spawned");
            if (_sawTwoPlayersAt >= 0f && Time.time - _sawTwoPlayersAt > 3f)
                ShotOnce(_role == Role.Host ? "2-host-sees-client" : "2-client-sees-host");
            if (_sawTwoPlayersAt >= 0f && Time.time - _sawTwoPlayersAt > 7f && _script == Script.None)
                ShotOnce(_role == Role.Host ? "3-host-sees-client-later" : "3-client-sees-host-later");
            if (_lostPeerAt >= 0f && Time.time - _lostPeerAt > 1.5f)
                ShotOnce("4-host-after-client-left");

            if (self != null && !_left)
                RunScript(t, self);

            // Bot: jump now and then so the other side sees vertical movement too.
            if (self != null && _turnSign != 0 && _script == Script.None && Time.time >= _nextJump)
            {
                _jumpThisFrame = true;
                _nextJump = Time.time + JumpEvery;
            }

            // Keep the OS cursor free so a test run doesn't trap the mouse (look still works: the
            // controller tracks its own captured state).
            if (self != null && Cursor.lockState != CursorLockMode.None)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }

            if (Time.time >= _nextStatus)
            {
                _nextStatus = Time.time + StatusInterval;
                LogStatus(t, cm, players, self);
            }

            if (_leaveAfter > 0f && t >= _leaveAfter && !_left && cm != null)
            {
                _left = true;
                _holdInteract = false;
                LogEvent("leaving");
                ShotOnce(_role == Role.Host ? "5-host-before-leave" : "5-client-before-leave");
                cm.Disconnect();
            }

            if (_quitAfter > 0f && t >= _quitAfter)
            {
                LogEvent("quit");
                _recorder?.StopRecording();
                _quitAfter = -1f;
                Application.Quit();
            }
        }

        private void OnDestroy()
        {
            TaskStation.LocalTaskCompleted -= OnLocalTaskCompleted;
            if (TaskSystem.Instance != null)
                TaskSystem.Instance.TaskCompleted -= OnServerTaskCompleted;
            if (ReferenceEquals(PlayerInputReader.Override, this))
                PlayerInputReader.Override = null;
        }

        // ------------------------------------------------------------------ scripted actions

        private void RunScript(float t, PlayerController self)
        {
            switch (_script)
            {
                case Script.None:
                    if (_buttonAt >= 0f && !_buttonDone && t >= _buttonAt)
                        BeginScript(Script.Button, self, FindStandPoint<DebugInteractable>());
                    else if (_napAt >= 0f && !_napDone && t >= _napAt)
                        BeginScript(Script.Nap, self, FindNapStandPoint());
                    break;

                case Script.Button:
                    float sinceButton = Time.time - _scriptStarted;
                    if (sinceButton > 0.5f && sinceButton < 0.6f && !_buttonDone)
                    {
                        _pressThisFrame = true;
                        _buttonDone = true;
                        LogEvent("pressed-button");
                    }
                    if (sinceButton > 1.5f)
                        EndScript();
                    break;

                case Script.Nap:
                    float sinceNap = Time.time - _scriptStarted;
                    _holdInteract = sinceNap > 0.5f && sinceNap < _napFor;
                    if (sinceNap > 4f)
                        ShotOnce("6-napping");
                    if (sinceNap >= _napFor + 1f)
                    {
                        _napDone = true;
                        _toggleViewThisFrame = true; // back to first person
                        LogEvent("nap-finished");
                        EndScript();
                    }
                    break;
            }
        }

        private void BeginScript(Script script, PlayerController self, Transform standPoint)
        {
            if (standPoint == null)
            {
                LogEvent($"no-stand-point-for-{script}");
                if (script == Script.Button) _buttonDone = true; else _napDone = true;
                return;
            }
            Teleport(self, standPoint);
            _pitchTarget = AimDownDegrees;
            _script = script;
            _scriptStarted = Time.time;
            if (script == Script.Nap)
                _toggleViewThisFrame = true; // third person so the video shows the pose
            LogEvent($"script-{script.ToString().ToLowerInvariant()} at {Vec(standPoint.position)}");
        }

        private void EndScript()
        {
            _script = Script.None;
            _holdInteract = false;
            _pitchTarget = 0f;
        }

        private static void Teleport(PlayerController self, Transform standPoint)
        {
            var cc = self.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            self.transform.SetPositionAndRotation(standPoint.position, Quaternion.Euler(0f, standPoint.eulerAngles.y, 0f));
            if (cc != null) cc.enabled = true;
        }

        private static Transform FindStandPoint<T>() where T : Component
        {
            T target = Object.FindAnyObjectByType<T>();
            return target != null ? target.transform.Find("StandPoint") : null;
        }

        private static Transform FindNapStandPoint()
        {
            foreach (TaskStation s in Object.FindObjectsByType<TaskStation>())
            {
                if (s.Type == StationType.Closet)
                    return s.transform.Find("StandPoint");
            }
            return null;
        }

        // ------------------------------------------------------------------ bot input

        private bool Circling => _turnSign != 0 && _script == Script.None && !_left && Players(out PlayerController self).Count > 0 && self != null;
        public Vector2 Move => Circling ? Vector2.up : Vector2.zero;

        public Vector2 LookDelta
        {
            get
            {
                // Pitch towards the target in one frame (mouse y down = look down).
                float pitchDelta = _pitchTarget - _pitch;
                Vector2 delta = Vector2.zero;
                if (Mathf.Abs(pitchDelta) > 0.01f)
                {
                    delta.y = -pitchDelta / MouseSensitivity;
                    _pitch = _pitchTarget;
                }
                if (Circling)
                    delta.x = _turnSign * TurnDegreesPerSecond * Time.deltaTime / MouseSensitivity;
                return delta;
            }
        }

        public bool Sprint => false;
        public bool JumpPressed => _jumpThisFrame;
        public bool ToggleViewPressed => _toggleViewThisFrame;
        public bool InteractHeld => _holdInteract;
        public bool InteractPressed => _pressThisFrame;

        // ------------------------------------------------------------------ reporting

        private void OnLocalTaskCompleted(string taskName, int points) => LogEvent($"toast {taskName.Replace(' ', '_')} +{points}");

        private void OnServerTaskCompleted(TaskInstance task, IReadOnlyList<int> contributors) =>
            LogEvent($"task-completed {task.Definition.DisplayName.Replace(' ', '_')} by {string.Join(",", contributors)}");

        private static List<PlayerController> Players(out PlayerController self)
        {
            self = null;
            var list = new List<PlayerController>(Object.FindObjectsByType<PlayerController>());
            foreach (PlayerController p in list)
            {
                if (p.IsOwner)
                    self = p;
            }
            return list;
        }

        private void LogStatus(float t, ConnectionManager cm, List<PlayerController> players, PlayerController self)
        {
            int owned = 0;
            var others = new StringBuilder();
            foreach (PlayerController p in players)
            {
                if (p.IsOwner)
                {
                    owned++;
                    continue;
                }
                PlayerIdentity id = p.GetComponent<PlayerIdentity>();
                PlayerPose pose = p.GetComponent<PlayerPose>();
                others.Append(others.Length == 0 ? "" : ";")
                      .Append(p.OwnerId.ToString(CultureInfo.InvariantCulture)).Append(':')
                      .Append(id != null ? id.DisplayName.Replace(' ', '_') : "?").Append('@')
                      .Append(Vec(p.transform.position))
                      .Append('~').Append(pose != null ? pose.Pose.ToString() : "?");
                CharacterAnimator anim = p.GetComponentInChildren<CharacterAnimator>();
                if (anim != null)
                    others.Append('^').Append(anim.CurrentStateName()).Append(':')
                          .Append(anim.Speed.ToString("F1", CultureInfo.InvariantCulture));
            }

            var stations = new StringBuilder();
            foreach (TaskStation s in Object.FindObjectsByType<TaskStation>())
            {
                if (string.IsNullOrEmpty(s.TaskName) && s.Progress01 <= 0f)
                    continue;
                stations.Append(stations.Length == 0 ? "" : ";")
                        .Append(s.name).Append(':').Append(s.TaskName.Replace(' ', '_')).Append(':')
                        .Append(s.Progress01.ToString("F2", CultureInfo.InvariantCulture)).Append(':')
                        .Append(s.WorkerCount.ToString(CultureInfo.InvariantCulture));
            }

            DebugInteractable button = Object.FindAnyObjectByType<DebugInteractable>();
            int cameras = 0;
            foreach (Camera c in Camera.allCameras)
            {
                if (c.isActiveAndEnabled)
                    cameras++;
            }

            int serverClients = cm != null && cm.IsServerRunning ? cm.NetworkManager.ServerManager.Clients.Count : -1;
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "[AutoPilot] STATUS t={0:F1} role={1} connected={2} serverClients={3} players={4} owned={5} cameras={6} buttonUses={7} self={8} others=[{9}] stations=[{10}]",
                t, _role, cm != null && cm.IsClientConnected, serverClients, players.Count, owned, cameras,
                button != null ? button.Uses : -1,
                self != null ? Vec(self.transform.position) : "-", others, stations));
        }

        private void ShotOnce(string name)
        {
            if (_recorder == null || !_shotsTaken.Add(name))
                return;
            _recorder.Shot(name);
            LogEvent($"shot {name}");
        }

        private void LogEvent(string what) =>
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[AutoPilot] EVENT t={0:F1} {1}", Time.time - _startTime, what));

        private static string Vec(Vector3 v) =>
            string.Format(CultureInfo.InvariantCulture, "({0:F2},{1:F2},{2:F2})", v.x, v.y, v.z);
    }
}
