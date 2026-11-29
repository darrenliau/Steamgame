using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PaperPushers.Networking;
using PaperPushers.Player;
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
    ///   -leaveAfter &lt;seconds&gt;      Leave the game this long after start
    ///   -quitAfter &lt;seconds&gt;       quit the app this long after start
    /// Prints "[AutoPilot] STATUS ..." once a second, and "[AutoPilot] EVENT ..." on milestones.
    /// </summary>
    public class AutoPilot : MonoBehaviour, IPlayerInputSource
    {
        private const float StatusInterval = 1f;
        private const float TurnDegreesPerSecond = 60f;
        private const float MouseSensitivity = 0.1f; // PlayerController default: degrees per pixel
        private const float JumpEvery = 5f;

        private enum Role { Host, Client }

        private Role _role;
        private string _address;
        private int _turnSign;
        private float _leaveAfter;
        private float _quitAfter;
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

            string capture = LaunchArgs.Get("-capture");
            if (!string.IsNullOrEmpty(capture))
                _recorder = FrameRecorder.Create(capture, FrameRecorder.CaptureSource.Screen, Screen.width, Screen.height, 15f);

            if (_turnSign != 0)
                PlayerInputReader.Override = this;
        }

        private IEnumerator Start()
        {
            _startTime = Time.time;
            _nextJump = _startTime + JumpEvery;
            LogEvent($"start role={_role} bot={_turnSign} leaveAfter={_leaveAfter} quitAfter={_quitAfter}");
            _recorder?.StartRecording();

            while (ConnectionManager.Instance == null)
                yield return null;
            ConnectionManager cm = ConnectionManager.Instance;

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
            if (_sawTwoPlayersAt >= 0f && Time.time - _sawTwoPlayersAt > 7f)
                ShotOnce(_role == Role.Host ? "3-host-sees-client-later" : "3-client-sees-host-later");
            if (_lostPeerAt >= 0f && Time.time - _lostPeerAt > 1.5f)
                ShotOnce("4-host-after-client-left");

            // Bot: jump now and then so the other side sees vertical movement too.
            if (self != null && _turnSign != 0 && Time.time >= _nextJump)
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
            if (ReferenceEquals(PlayerInputReader.Override, this))
                PlayerInputReader.Override = null;
        }

        // ------------------------------------------------------------------ bot input

        private bool BotActive => !_left && Players(out PlayerController self).Count > 0 && self != null;
        public Vector2 Move => BotActive ? Vector2.up : Vector2.zero;
        public Vector2 LookDelta =>
            BotActive ? new Vector2(_turnSign * TurnDegreesPerSecond * Time.deltaTime / MouseSensitivity, 0f) : Vector2.zero;
        public bool Sprint => false;
        public bool JumpPressed => _jumpThisFrame;
        public bool ToggleViewPressed => false;

        // ------------------------------------------------------------------ reporting

        private static List<PlayerController> Players(out PlayerController self)
        {
            self = null;
            var list = new List<PlayerController>(Object.FindObjectsByType<PlayerController>(FindObjectsSortMode.None));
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
                others.Append(others.Length == 0 ? "" : ";")
                      .Append(p.OwnerId.ToString(CultureInfo.InvariantCulture)).Append(':')
                      .Append(id != null ? id.DisplayName.Replace(' ', '_') : "?").Append('@')
                      .Append(Vec(p.transform.position));
            }

            int cameras = 0;
            foreach (Camera c in Camera.allCameras)
            {
                if (c.isActiveAndEnabled)
                    cameras++;
            }

            int serverClients = cm != null && cm.IsServerRunning ? cm.NetworkManager.ServerManager.Clients.Count : -1;
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "[AutoPilot] STATUS t={0:F1} role={1} connected={2} serverClients={3} players={4} owned={5} cameras={6} self={7} others=[{8}]",
                t, _role, cm != null && cm.IsClientConnected, serverClients, players.Count, owned, cameras,
                self != null ? Vec(self.transform.position) : "-", others));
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
