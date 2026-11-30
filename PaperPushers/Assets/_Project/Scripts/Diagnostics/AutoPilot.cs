using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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
    ///   -snitchAt &lt;seconds&gt;        go to your team's office phone and snitch (P4.5)
    ///   -bossCatchAt &lt;seconds&gt;     host: the Boss "catches" the last player to join (network check of the catch broadcast)
    ///   -bossPassive                host: the Boss patrols and notices, but never catches (keeps scripted timelines intact)
    ///   -voiceTone                  use a test tone instead of the (Steam) microphone (P5)
    ///   -talkAt &lt;seconds&gt; -talkFor &lt;seconds&gt;  hold push-to-talk for a while
    ///   -drawFace &lt;seed&gt;            draw a face (generated from the seed) and send it when joining (P6)
    ///   -kickAt &lt;seconds&gt;          host: kick the last player to join (P6.3)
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
        private enum Script { None, Button, Nap, Fish, Pizza, Snitch }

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
        private float _fishAt;
        private float _pizzaAt;
        private string _pizzaSide;
        private bool _fishDone;
        private bool _pizzaDone;
        private bool _dropThisFrame;
        private bool _walkForward;
        private float _pendingYaw;
        private float _pizzaLiftedAt = -1f;
        private int _lastPlayerCount;
        private float _startShiftAt;
        private bool _shiftStarted;
        private float _snitchAt;
        private bool _snitchDone;
        private float _bossCatchAt;
        private bool _bossCatchDone;
        private float _talkAt = -1f;
        private float _kickAt = -1f;
        private bool _kickDone;
        private bool _wasConnected;
        private float _talkFor;
        private readonly HashSet<int> _heardFrom = new HashSet<int>();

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
            _fishAt = LaunchArgs.GetFloat("-fishAt", -1f);
            _pizzaAt = LaunchArgs.GetFloat("-pizzaAt", -1f);
            _pizzaSide = (LaunchArgs.Get("-pizzaSide") ?? "A").ToUpperInvariant();
            _startShiftAt = LaunchArgs.GetFloat("-startShiftAt", -1f);
            _snitchAt = LaunchArgs.GetFloat("-snitchAt", -1f);
            _talkAt = LaunchArgs.GetFloat("-talkAt", -1f);
            _talkFor = LaunchArgs.GetFloat("-talkFor", 4f);
            _kickAt = LaunchArgs.GetFloat("-kickAt", -1f);
            string faceSeed = LaunchArgs.Get("-drawFace");
            if (faceSeed != null && int.TryParse(faceSeed, out int seed))
            {
                byte[] png = Appearance.FaceStorage.EncodePng(GenerateFace(seed));
                Appearance.AppearanceRegistry.LocalFaceOverride = png;
                LogEvent($"my-face hash={Appearance.FaceRules.Hash(png)}");
            }
            if (LaunchArgs.Has("-voiceTone"))
                Voice.VoiceChat.SourceOverride = () => new Voice.ToneVoiceSource();
            Voice.VoiceChat.Heard += OnVoiceHeard;
            _bossCatchAt = LaunchArgs.GetFloat("-bossCatchAt", -1f);

            string capture = LaunchArgs.Get("-capture");
            if (!string.IsNullOrEmpty(capture))
                _recorder = FrameRecorder.Create(capture, FrameRecorder.CaptureSource.Screen, Screen.width, Screen.height, 15f);

            if (_turnSign != 0 || _buttonAt >= 0f || _napAt >= 0f || _fishAt >= 0f || _pizzaAt >= 0f || _snitchAt >= 0f || _talkAt >= 0f)
                PlayerInputReader.Override = this;

            TaskStation.LocalTaskCompleted += OnLocalTaskCompleted;
            AI.BossAI.Announced += OnAnnounced;
            Match.PenaltySystem.Caught += OnCaught;
            Match.PenaltySystem.Announced += OnAnnounced;
        }

        // P5: voice — first packet from each speaker, and per-speaker stats in the status line.
        private void OnVoiceHeard(Voice.VoiceChat speaker)
        {
            if (_heardFrom.Add(speaker.OwnerId))
                LogEvent($"voice-heard client {speaker.OwnerId}");
        }

        /// <summary>" voiceSent=N voice=[id:packets:gaps:lost:gain:muffled:route;…]" for everyone we've heard.</summary>
        private static string VoiceStatus()
        {
            var sb = new StringBuilder();
            int sent = 0;
            foreach (Voice.VoiceChat v in Object.FindObjectsByType<Voice.VoiceChat>())
            {
                if (v.IsOwner)
                {
                    sent = v.PacketsSent;
                    continue;
                }
                Voice.VoicePlayback p = v.Playback;
                if (p == null || p.PacketsReceived == 0)
                    continue;
                sb.Append(sb.Length == 0 ? "" : ";").Append(string.Format(CultureInfo.InvariantCulture, "{0}:{1}:{2}:{3}:{4:F2}:{5}:{6}",
                    v.OwnerId, p.PacketsReceived, p.Buffer?.Gaps ?? 0, p.Buffer?.LostPackets ?? 0, p.Gain, p.Muffled ? 1 : 0, p.Route));
            }
            return string.Format(CultureInfo.InvariantCulture, " voiceSent={0} voice=[{1}]", sent, sb);
        }

        // P6: faces this window has, as " faces=[clientId:hash;…]".
        private static string FacesStatus()
        {
            Appearance.AppearanceRegistry r = Appearance.AppearanceRegistry.Instance;
            if (r == null)
                return string.Empty;
            string all = string.Join(";", r.ClientsWithFaces.OrderBy(id => id)
                .Select(id => string.Format(CultureInfo.InvariantCulture, "{0}:{1}", id, r.FaceHash(id))));
            return $" faces=[{all}]";
        }

        /// <summary>A simple, different face per seed: two eyes and a mouth in seed-picked colours and places.</summary>
        private static Appearance.FaceDrawing GenerateFace(int seed)
        {
            var rng = new System.Random(seed);
            var d = new Appearance.FaceDrawing();
            Color32 eyes = Appearance.FaceDrawing.Palette[rng.Next(Appearance.FaceDrawing.Palette.Length)];
            Color32 mouth = Appearance.FaceDrawing.Palette[4 + rng.Next(8)];
            int eyeY = 160 + rng.Next(30), spread = 40 + rng.Next(25);
            d.Stamp(128 - spread, eyeY, 8 + rng.Next(6), eyes);
            d.Stamp(128 + spread, eyeY, 8 + rng.Next(6), eyes);
            int mouthY = 70 + rng.Next(30);
            d.Line(80, mouthY + rng.Next(20), 128, mouthY, 5, mouth);
            d.Line(128, mouthY, 176, mouthY + rng.Next(20), 5, mouth);
            return d;
        }

        // P4: what every window hears about the Boss.
        private void OnAnnounced(string text) => LogEvent($"announce {text.Replace(' ', '_')}");

        private void OnCaught(Match.CatchReport r) =>
            LogEvent($"caught {r.Name.Replace(' ', '_')} reason={r.Reason.Replace(' ', '_')} warning={r.Warnings}/{r.WarningsForHr} hr={r.SentToHr}");

        /// <summary>" boss=(x,y,z)~Patrol~0.25" (position, state, suspicion) as this window sees him.</summary>
        private static string BossStatus()
        {
            AI.BossAI boss = AI.BossAI.Instance;
            return boss == null ? string.Empty : string.Format(CultureInfo.InvariantCulture, " boss={0}~{1}~{2:F2}",
                Vec(boss.transform.position), boss.State, boss.Suspicion);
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
            HookMatch();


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
            _dropThisFrame = false;
            _toggleViewThisFrame = false;

            if (cm != null && cm.IsClientConnected && _connectedAt < 0f)
            {
                _connectedAt = Time.time;
                LogEvent("connected");
                _wasConnected = true;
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
            if (players.Count < _lastPlayerCount && !_left)
                LogEvent($"player-left now {players.Count}");
            _lastPlayerCount = players.Count;

            // Screenshots at milestones (each once).
            if (_connectedAt >= 0f && Time.time - _connectedAt > 2f)
                ShotOnce(_role == Role.Host ? "1-host-spawned" : "1-client-spawned");
            if (_sawTwoPlayersAt >= 0f && Time.time - _sawTwoPlayersAt > 3f)
                ShotOnce(_role == Role.Host ? "2-host-sees-client" : "2-client-sees-host");
            if (_sawTwoPlayersAt >= 0f && Time.time - _sawTwoPlayersAt > 7f && _script == Script.None)
                ShotOnce(_role == Role.Host ? "3-host-sees-client-later" : "3-client-sees-host-later");
            if (_lostPeerAt >= 0f && Time.time - _lostPeerAt > 1.5f)
                ShotOnce("4-host-after-client-left");

            if (_startShiftAt >= 0f && !_shiftStarted && t >= _startShiftAt && _role == Role.Host && Match.MatchController.Instance != null)
            {
                _shiftStarted = Match.MatchController.Instance.ServerStartShift();
                LogEvent($"start-shift ok={_shiftStarted}");
            }

            // P6.3: being kicked shows up as losing the connection without having pressed Leave.
            if (_wasConnected && cm != null && !cm.IsClientConnected && !_left)
            {
                _wasConnected = false;
                LogEvent("disconnected");
            }
            if (_kickAt >= 0f && !_kickDone && t >= _kickAt && _role == Role.Host && cm != null)
            {
                _kickDone = true;
                PlayerController victim = players.Where(p => !p.IsOwner).OrderByDescending(p => p.OwnerId).FirstOrDefault();
                if (victim != null)
                    LogEvent($"kick client {victim.OwnerId} ok={cm.ServerKick(victim.OwnerId)}");
            }

            if (_bossCatchAt >= 0f && !_bossCatchDone && t >= _bossCatchAt && _role == Role.Host && Match.PenaltySystem.Instance != null)
            {
                _bossCatchDone = true;
                PlayerController victim = players.Where(p => !p.IsOwner).OrderByDescending(p => p.OwnerId).FirstOrDefault();
                if (victim != null)
                {
                    LogEvent($"debug-catch client {victim.OwnerId}");
                    Match.PenaltySystem.Instance.ServerCatch(victim, "a debug catch", null);
                }
            }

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
            AI.BossAI.Announced -= OnAnnounced;
            Match.PenaltySystem.Caught -= OnCaught;
            Match.PenaltySystem.Announced -= OnAnnounced;
            Voice.VoiceChat.Heard -= OnVoiceHeard;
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
                    else if (_fishAt >= 0f && !_fishDone && t >= _fishAt)
                        BeginScript(Script.Fish, self, FindSpawnerStandPoint("Fish", "StandPoint"));
                    else if (_pizzaAt >= 0f && !_pizzaDone && t >= _pizzaAt)
                        BeginScript(Script.Pizza, self, FindSpawnerStandPoint("Pizza Box", "StandPoint" + _pizzaSide));
                    else if (_snitchAt >= 0f && !_snitchDone && t >= _snitchAt)
                    {
                        BeginScript(Script.Snitch, self, FindPhoneStandPoint());
                        _pitchTarget = 45f; // the phone sits low on the desk
                    }
                    break;

                case Script.Snitch:
                    float sinceSnitch = Time.time - _scriptStarted;
                    if (sinceSnitch > 1.0f && sinceSnitch < 1.1f && !_snitchDone)
                    {
                        _pressThisFrame = true;
                        _snitchDone = true;
                        LogEvent("pressed-phone");
                    }
                    if (sinceSnitch > 2f)
                        EndScript();
                    break;

                case Script.Fish:
                    // Take a fish from the fridge, carry it to the microwave, hold E until it's in.
                    float sinceFish = Time.time - _scriptStarted;
                    if (sinceFish > 0.5f && sinceFish < 0.6f)
                    {
                        _pressThisFrame = true;
                        LogEvent("take-fish");
                    }
                    if (sinceFish > 1.6f && sinceFish < 1.7f)
                    {
                        Transform microwave = FindStationStandPoint(StationType.Microwave);
                        if (microwave != null)
                            Teleport(self, microwave);
                        ShotOnce(_role == Role.Host ? "7-host-carrying-fish" : "7-client-carrying-fish");
                        LogEvent("at-microwave");
                    }
                    _holdInteract = sinceFish > 2.2f && sinceFish < 6f;
                    if (sinceFish >= 6.5f)
                    {
                        _fishDone = true;
                        LogEvent("fish-finished");
                        EndScript();
                    }
                    break;

                case Script.Pizza:
                    // Grab one side of the pizza box; once both sides are held, turn round, walk 2 s, drop.
                    float sincePizza = Time.time - _scriptStarted;
                    if (sincePizza > 0.5f && sincePizza < 0.6f)
                    {
                        _pressThisFrame = true;
                        LogEvent("grab-pizza");
                    }
                    CarrySystem carry = self.GetComponent<CarrySystem>();
                    if (_pizzaLiftedAt < 0f && carry != null && carry.IsCarrying)
                    {
                        _pizzaLiftedAt = Time.time;
                        _pendingYaw = 180f;   // turn round together…
                        _pitchTarget = 0f;    // …and look ahead
                        LogEvent("pizza-lifted");
                    }
                    if (_pizzaLiftedAt >= 0f)
                    {
                        float carried = Time.time - _pizzaLiftedAt;
                        _walkForward = carried > 0.6f && carried < 2.6f;
                        if (carried > 1.5f)
                            ShotOnce(_role == Role.Host ? "8-host-carrying-pizza" : "8-client-carrying-pizza");
                        if (carried > 3f && carried < 3.1f)
                        {
                            _dropThisFrame = true;
                            LogEvent("drop-pizza");
                        }
                    }
                    if ((_pizzaLiftedAt >= 0f && Time.time - _pizzaLiftedAt > 4f) || sincePizza > 12f)
                    {
                        if (_pizzaLiftedAt < 0f)
                            LogEvent("pizza-never-lifted");
                        _walkForward = false;
                        _pizzaDone = true;
                        EndScript();
                    }
                    break;

                case Script.Button:
                    float sinceButton = Time.time - _scriptStarted;
                    if (sinceButton > 1.0f && sinceButton < 1.1f && !_buttonDone)
                    {
                        _pressThisFrame = true;
                        _buttonDone = true;
                        LogEvent("pressed-button");
                    }
                    if (sinceButton > 2f)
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
                if (script == Script.Button) _buttonDone = true;
                else if (script == Script.Nap) _napDone = true;
                else if (script == Script.Fish) _fishDone = true;
                else if (script == Script.Snitch) _snitchDone = true;
                else _pizzaDone = true;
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

        /// <summary>Stand point on the spawner of a given item (by display name).</summary>
        private static Transform FindSpawnerStandPoint(string itemName, string standPointName)
        {
            foreach (ItemSpawner s in Object.FindObjectsByType<ItemSpawner>())
            {
                if (s.ItemPrefab != null && s.ItemPrefab.DisplayName == itemName)
                    return s.transform.Find(standPointName);
            }
            return null;
        }

        private static Transform FindStationStandPoint(StationType type)
        {
            foreach (TaskStation s in Object.FindObjectsByType<TaskStation>())
            {
                if (s.Type == type)
                    return s.transform.Find("StandPoint");
            }
            return null;
        }

        /// <summary>The office phone on your team's side (Phone_Accounts / Phone_Marketing).</summary>
        private static Transform FindPhoneStandPoint()
        {
            int me = FishNet.InstanceFinder.ClientManager?.Connection?.ClientId ?? -1;
            string team = Match.TeamManager.Instance != null ? Match.TeamManager.NameOf(Match.TeamManager.Instance.TeamOf(me)) : "";
            Interaction.SnitchPhone fallback = null;
            foreach (Interaction.SnitchPhone phone in Object.FindObjectsByType<Interaction.SnitchPhone>())
            {
                fallback ??= phone;
                if (phone.name.EndsWith(team))
                    return phone.transform.Find("StandPoint");
            }
            return fallback != null ? fallback.transform.Find("StandPoint") : null;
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
        public Vector2 Move => Circling || _walkForward ? Vector2.up : Vector2.zero;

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
                if (Mathf.Abs(_pendingYaw) > 0.01f)
                {
                    delta.x += _pendingYaw / MouseSensitivity;
                    _pendingYaw = 0f;
                }
                return delta;
            }
        }

        public bool Sprint => false;
        public bool JumpPressed => _jumpThisFrame;
        public bool ToggleViewPressed => _toggleViewThisFrame;
        public bool InteractHeld => _holdInteract;
        public bool InteractPressed => _pressThisFrame;
        public bool DropPressed => _dropThisFrame;
        public bool LookBusyHeld => false;
        public bool TalkHeld => _talkAt >= 0f && _talkFor > 0f && Time.time - _startTime >= _talkAt && Time.time - _startTime < _talkAt + _talkFor;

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
            // World cameras vs. depth-only overlays (the first-person viewmodel camera).
            int cameras = 0, overlays = 0;
            foreach (Camera c in Camera.allCameras)
            {
                if (!c.isActiveAndEnabled)
                    continue;
                if (c.clearFlags == CameraClearFlags.Depth)
                    overlays++;
                else
                    cameras++;
            }

            // P7.3b: first-person bits (hidden head, viewmodel arms) must only ever apply to your own player.
            int fpRemote = 0;
            bool selfHeadHidden = false;
            foreach (PlayerController p in players)
            {
                FirstPersonView fpv = p.GetComponent<FirstPersonView>();
                if (fpv == null)
                    continue;
                bool firstPersonBits = fpv.HeadHidden || fpv.ViewmodelActive ||
                                       (fpv.HeadBone != null && fpv.HeadBone.lossyScale.magnitude < 0.1f);
                if (p.IsOwner)
                    selfHeadHidden = fpv.HeadHidden;
                else if (firstPersonBits)
                    fpRemote++;
            }

            int serverClients = cm != null && cm.IsServerRunning ? cm.NetworkManager.ServerManager.Clients.Count : -1;
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "[AutoPilot] STATUS t={0:F1} role={1} connected={2} serverClients={3} players={4} owned={5} cameras={6} buttonUses={7} self={8} others=[{9}] stations=[{10}] items=[{11}]",
                t, _role, cm != null && cm.IsClientConnected, serverClients, players.Count, owned, cameras,
                button != null ? button.Uses : -1,
                self != null ? Vec(self.transform.position) : "-", others, stations, ItemsStatus())
                + string.Format(CultureInfo.InvariantCulture, " overlays={0} fpRemote={1} selfHeadHidden={2}", overlays, fpRemote, selfHeadHidden)
                + BossStatus()
                + VoiceStatus()
                + FacesStatus()
                + MatchStatus());
        }

        // ------------------------------------------------------------------ match (P3)

        private void HookMatch()
        {
            Match.MatchController m = Match.MatchController.Instance;
            if (m == null)
                return;
            m.PhaseChanged += phase =>
            {
                LogEvent($"phase {phase}");
                if (phase == Match.MatchPhase.Results)
                {
                    Match.ScoreSystem s = Match.ScoreSystem.Instance;
                    LogEvent($"results A={s?.Score(Match.TeamId.Accounts)} M={s?.Score(Match.TeamId.Marketing)} winner={Match.TeamManager.NameOf(m.Winner)}");
                    ShotOnce(_role == Role.Host ? "9-host-results" : "9-client-results");
                }
                if (phase == Match.MatchPhase.Briefing)
                    _shotBriefingAt = Time.time + 1f;
            };
            m.HourChanged += hour => LogEvent($"hour {hour:00}:00 utc={System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}" +
                                              (AI.BossAI.Instance != null ? $" boss={Vec(AI.BossAI.Instance.transform.position)}" : ""));
        }

        private float _shotBriefingAt = -1f;

        /// <summary>" phase=Shift clock=12:30 team=Accounts teams=[0:Accounts,1:Marketing] scores=[A:15,M:13]".</summary>
        private string MatchStatus()
        {
            if (_shotBriefingAt > 0f && Time.time >= _shotBriefingAt)
            {
                _shotBriefingAt = -1f;
                ShotOnce(_role == Role.Host ? "0-host-briefing" : "0-client-briefing");
            }
            Match.MatchController m = Match.MatchController.Instance;
            Match.TeamManager teams = Match.TeamManager.Instance;
            Match.ScoreSystem s = Match.ScoreSystem.Instance;
            if (m == null || teams == null)
                return "";
            int me = FishNet.InstanceFinder.ClientManager?.Connection?.ClientId ?? -1;
            string all = string.Join(",", teams.Players.OrderBy(id => id).Select(id => $"{id}:{Match.TeamManager.NameOf(teams.TeamOf(id))}"));
            return string.Format(CultureInfo.InvariantCulture, " phase={0} clock={1} team={2} teams=[{3}] scores=[A:{4},M:{5}]",
                m.Phase, m.ClockText, Match.TeamManager.NameOf(teams.TeamOf(me)), all,
                s?.Score(Match.TeamId.Accounts) ?? 0, s?.Score(Match.TeamId.Marketing) ?? 0);
        }

        /// <summary>name#id:holderIds:lifted@(x,y,z) for every item, e.g. Pizza_Box#41:0,1:1@(0.1,1.2,-9.3).</summary>
        private static string ItemsStatus()
        {
            var sb = new StringBuilder();
            foreach (NetworkItem item in NetworkItem.All)
            {
                if (item == null || !item.IsSpawned)
                    continue;
                string holders = item.HolderCount == 0 ? "-" :
                    string.Join(",", new[] { item.HolderA, item.HolderB }
                        .Where(h => h != null).Select(h => h.OwnerId.ToString(CultureInfo.InvariantCulture)));
                sb.Append(sb.Length == 0 ? "" : ";")
                  .Append(item.DisplayName.Replace(' ', '_')).Append('#').Append(item.ObjectId).Append(':')
                  .Append(holders).Append(':').Append(item.IsLifted ? '1' : '0').Append('@')
                  .Append(Vec(item.transform.position));
            }
            return sb.ToString();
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
