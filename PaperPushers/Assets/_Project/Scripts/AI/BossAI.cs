using System;
using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using PaperPushers.Diagnostics;
using PaperPushers.Match;
using PaperPushers.Player;
using UnityEngine;
using UnityEngine.AI;

namespace PaperPushers.AI
{
    /// <summary>
    /// The Boss (PLAN Phase 4; ARCHITECTURE §6.4). Host only: a <see cref="BossBrain"/> decides, a NavMeshAgent walks,
    /// <see cref="BossPerception"/> sees and hears. Everyone else sees him through a NetworkTransform plus the synced
    /// state / suspicion meter / target, which drive his poses and the meter above his head.
    /// At his desk outside the shift; patrols, investigates, confronts and lectures during it.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class BossAI : NetworkBehaviour
    {
        [SerializeField] private BossProfile profile;
        [SerializeField] private NavMeshAgent agent;
        [SerializeField] private BossPerception perception;
        [SerializeField] private CharacterAnimator characterAnimator;
        [SerializeField] private CharacterAppearance appearance;
        [Tooltip("His desk: where he sits out the lobby and answers the phone.")]
        [SerializeField] private Transform home;
        [SerializeField] private Transform[] waypoints = Array.Empty<Transform>();
        [SerializeField] private Color suit = new Color(0.16f, 0.17f, 0.21f);

        private readonly SyncVar<BossState> _state = new SyncVar<BossState>(BossState.Idle);
        private readonly SyncVar<float> _suspicion = new SyncVar<float>(0f);
        private readonly SyncVar<int> _target = new SyncVar<int>(-1);
        /// <summary>Shift-seconds when the fire alarm / phone can be used again.</summary>
        private readonly SyncVar<float> _distractReadyAt = new SyncVar<float>(0f);

        public static BossAI Instance { get; private set; }

        /// <summary>New Bosses start passive (notice, never catch) — tests and bot runs set this; also <c>-bossPassive</c>.</summary>
        public static bool DefaultPassive { get; set; }

        /// <summary>Every client: the Boss changed state (UI, audio).</summary>
        public event Action<BossState> StateChanged;
        /// <summary>Every client: a big announcement ("FIRE ALARM!", "Someone snitched!").</summary>
        public static event Action<string> Announced;

        public BossState State => _state.Value;
        public float Suspicion => _suspicion.Value;
        public int TargetClientId => _target.Value;
        public BossProfile Profile => profile;
        public bool DistractReady => PenaltyRules.Ready(_distractReadyAt.Value, ShiftNow);
        public float DistractSecondsLeft => Mathf.Max(0f, _distractReadyAt.Value - ShiftNow);

        // ------------------------------------------------------------------ host state
        private BossBrain _brain;
        private readonly List<BossSighting> _sightings = new List<BossSighting>();
        private readonly Dictionary<int, SuspectStatus> _statuses = new Dictionary<int, SuspectStatus>();
        private readonly HashSet<int> _seenLastTick = new HashSet<int>();
        private Vector3 _lastSetDestination = new Vector3(float.MaxValue, 0f, 0f);
        private float _destinationSetAt;
        private float _lookSign = 1f;

        /// <summary>Host: the decision-maker (tests read it).</summary>
        public BossBrain Brain => _brain;
        /// <summary>Host: loudness of the last noise as he heard it (after distance and walls).</summary>
        public float LastHeard { get; private set; }
        public NavMeshAgent Agent => agent;

        public bool Passive
        {
            get => _brain != null ? _brain.Passive : DefaultPassive;
            set
            {
                if (_brain != null)
                    _brain.Passive = value;
            }
        }

        private static float ShiftNow => MatchController.Instance != null ? MatchController.Instance.ShiftSeconds : 0f;

        private void Awake()
        {
            Instance = this;
            if (agent == null)
                agent = GetComponent<NavMeshAgent>();
            if (perception == null)
                perception = GetComponent<BossPerception>();
            agent.enabled = false; // only the host steers him
            // Dark suit (jacket + trousers), grey slicked hair; the red tie is part of his model.
            if (appearance != null)
                appearance.ApplyExact(bodyIndex: 0, hairIndex: 0, darkSkin: false, shirt: suit, trousersColour: suit);
            _state.OnChange += OnStateChanged;
        }

        private void OnDestroy()
        {
            _state.OnChange -= OnStateChanged;
            if (Instance == this)
                Instance = null;
        }

        // ------------------------------------------------------------------ lifecycle

        public override void OnStartServer()
        {
            base.OnStartServer();
            var points = new List<Vector3>();
            foreach (Transform t in waypoints)
            {
                if (t != null)
                    points.Add(t.position);
            }
            _brain = new BossBrain(profile, points, home != null ? home.position : transform.position)
            {
                Passive = DefaultPassive || LaunchArgs.Has("-bossPassive"),
            };
            _brain.Caught += OnCaught;
            _brain.StateChanged += s => Debug.Log($"[Boss] {s}" + (_brain.Target >= 0 ? $" (client {_brain.Target})" : string.Empty));

            agent.enabled = true;
            if (!agent.isOnNavMesh)
                Debug.LogError("[Boss] Not on the NavMesh — rebuild the dev scene (Paper Pushers → Setup → Build Dev Scene).");

            NoiseSystem.NoiseEmitted += OnNoise;
            if (MatchController.Instance != null)
            {
                MatchController.Instance.PhaseChanged += OnPhaseChanged;
                OnPhaseChanged(MatchController.Instance.Phase);
            }
            Debug.Log($"[Boss] Online with {points.Count} waypoints{(Passive ? " (passive)" : string.Empty)}");
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            NoiseSystem.NoiseEmitted -= OnNoise;
            if (MatchController.Instance != null)
                MatchController.Instance.PhaseChanged -= OnPhaseChanged;
            if (agent != null)
                agent.enabled = false;
            _brain = null;
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            ApplyPose(_state.Value);
        }

        private void OnPhaseChanged(MatchPhase phase)
        {
            if (_brain == null)
                return;
            _brain.SetActive(phase == MatchPhase.Shift);
            if (phase == MatchPhase.Briefing)
                _distractReadyAt.Value = 0f;
        }

        // ------------------------------------------------------------------ host tick

        private void Update()
        {
            // _brain only exists while hosting; check it first (IsServerInitialized throws before networking starts).
            if (_brain == null || !IsServerInitialized || !agent.enabled || !agent.isOnNavMesh)
                return;

            float dt = Time.deltaTime;
            MatchController match = MatchController.Instance;
            float escalation = match != null && match.Phase == MatchPhase.Shift ? BossRules.Escalation(match.ClockMinutes) : 0f;
            _brain.Escalation = escalation;

            _sightings.Clear();
            _statuses.Clear();
            BossState s = _brain.State;
            bool watching = s == BossState.Patrol || s == BossState.Investigate || s == BossState.Confront;
            perception.Look(profile, escalation, watching ? _sightings : null, _statuses);
            RecordSightings();

            _brain.Tick(dt, transform.position, Arrived(), _sightings, TargetStatus);
            Steer(dt, escalation);

            if (_state.Value != _brain.State)
                _state.Value = _brain.State;
            float suspicion = _brain.Suspicion;
            if (Mathf.Abs(_suspicion.Value - suspicion) >= 0.02f || (suspicion <= 0f && _suspicion.Value > 0f) || (suspicion >= 1f && _suspicion.Value < 1f))
                _suspicion.Value = suspicion;
            if (_target.Value != _brain.Target)
                _target.Value = _brain.Target;
        }

        private BossTargetStatus TargetStatus(int clientId)
        {
            PlayerController p = perception.Find(clientId);
            if (p == null)
                return BossTargetStatus.Gone;
            SuspectStatus st = _statuses.TryGetValue(clientId, out SuspectStatus cached) ? cached : BossPerception.Evaluate(p);
            return new BossTargetStatus(true, p.transform.position, st.Suspicious, st.Busy);
        }

        private bool Arrived()
        {
            if (Time.time - _destinationSetAt < 0.25f || agent.pathPending)
                return false;
            if (agent.remainingDistance <= agent.stoppingDistance + 0.35f)
                return true;
            // Couldn't get all the way (noise inside furniture): close enough once he stops.
            return agent.pathStatus != NavMeshPathStatus.PathComplete && agent.velocity.sqrMagnitude < 0.01f && agent.remainingDistance < 2.5f;
        }

        private void Steer(float dt, float escalation)
        {
            BossState s = _brain.State;
            float speed;
            switch (s)
            {
                case BossState.Confront: speed = profile.chaseSpeed; break;
                case BossState.Investigate: speed = _brain.Hurrying ? profile.tipSpeed : profile.investigateSpeed; break;
                case BossState.Distracted: speed = profile.investigateSpeed; break;
                case BossState.Lecture: speed = 0f; break;
                default: speed = profile.Escalated(profile.patrolSpeed, profile.patrolSpeedAt5pm, escalation); break;
            }
            bool holding = Time.time < _holdUntil;
            agent.speed = speed;
            agent.isStopped = s == BossState.Lecture || holding;
            if (holding)
                return;

            Vector3 destination = _brain.Destination;
            if ((destination - _lastSetDestination).sqrMagnitude > 0.04f)
            {
                Vector3 goal = NavMesh.SamplePosition(destination, out NavMeshHit hit, 2.5f, NavMesh.AllAreas) ? hit.position : destination;
                agent.SetDestination(goal);
                _lastSetDestination = destination;
                _destinationSetAt = Time.time;
            }

            if (s == BossState.Lecture)
            {
                // Face whoever he's telling off.
                PlayerController victim = perception.Find(_brain.Target >= 0 ? _brain.Target : _target.Value);
                if (victim != null)
                    TurnTowards(victim.transform.position, 360f, dt);
            }
            else if (_brain.LookingAround)
            {
                // Scan the room while standing at a waypoint or after investigating.
                transform.Rotate(0f, _lookSign * 70f * dt, 0f);
                if (UnityEngine.Random.value < dt * 0.4f)
                    _lookSign = -_lookSign;
            }
            else if (s == BossState.Idle && agent.remainingDistance <= agent.stoppingDistance + 0.35f && !agent.pathPending)
            {
                // Behind his desk, facing the door.
                TurnTowards(transform.position + Vector3.back, 180f, dt);
            }
        }

        private void TurnTowards(Vector3 point, float degreesPerSecond, float dt)
        {
            Vector3 to = point - transform.position;
            to.y = 0f;
            if (to.sqrMagnitude < 0.01f)
                return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), degreesPerSecond * dt);
        }

        /// <summary>"Ghost" award: anyone newly seen slacking loses their ghost status.</summary>
        private void RecordSightings()
        {
            MatchController match = MatchController.Instance;
            AwardTracker awards = match != null ? match.GetComponent<AwardTracker>() : null;
            foreach (BossSighting s in _sightings)
            {
                if (!_seenLastTick.Contains(s.ClientId) && awards != null && match.Phase == MatchPhase.Shift)
                    awards.ServerRecordSighting(s.ClientId);
            }
            _seenLastTick.Clear();
            foreach (BossSighting s in _sightings)
                _seenLastTick.Add(s.ClientId);
        }

        // ------------------------------------------------------------------ events

        private void OnNoise(NoiseEvent e)
        {
            if (_brain == null)
                return;
            Vector3 me = transform.position;
            float distance = Vector2.Distance(new Vector2(me.x, me.z), new Vector2(e.Position.x, e.Position.z));
            int walls = perception.WallsBetween(me, e.Position, profile.eyeHeight);
            float heard = BossRules.Heard(e.Loudness, distance, walls, profile.hearingRange, profile.wallAttenuation);
            LastHeard = heard;
            if (heard >= profile.investigateThreshold && _brain.State != BossState.Idle)
                Debug.Log($"[Boss] Heard {e.Type} ({heard:F2} at {distance:F1} m, {walls} wall(s))");
            _brain.Hear(e.Position, heard);
        }

        private void OnCaught(int clientId)
        {
            PlayerController victim = perception.Find(clientId);
            if (victim == null)
                return;
            SuspectStatus status = _statuses.TryGetValue(clientId, out SuspectStatus s) && s.Suspicious ? s : LastKnownStatus(clientId, victim);
            RpcPoint();
            PenaltySystem.Instance?.ServerCatch(victim, status.Reason, status.Task);
        }

        // Within the evidence grace they may have just stopped: use what they were doing a moment ago.
        private SuspectStatus LastKnownStatus(int clientId, PlayerController victim)
        {
            SuspectStatus now = BossPerception.Evaluate(victim);
            return now.Suspicious ? now : new SuspectStatus(true, false, _lastReason.TryGetValue(clientId, out string r) ? r : "slacking off", _lastTask.TryGetValue(clientId, out var t) ? t : null);
        }

        private readonly Dictionary<int, string> _lastReason = new Dictionary<int, string>();
        private readonly Dictionary<int, Tasks.TaskDefinition> _lastTask = new Dictionary<int, Tasks.TaskDefinition>();

        private void LateUpdate()
        {
            if (_brain == null)
                return;
            foreach (KeyValuePair<int, SuspectStatus> kv in _statuses)
            {
                if (!kv.Value.Suspicious)
                    continue;
                _lastReason[kv.Key] = kv.Value.Reason;
                _lastTask[kv.Key] = kv.Value.Task;
            }
        }

        // ------------------------------------------------------------------ host API (phones, alarms, tests)

        /// <summary>Snitch tip: he hurries to <paramref name="position"/> to look.</summary>
        public void ServerTip(Vector3 position)
        {
            if (_brain == null)
                return;
            _brain.Tip(position);
            Debug.Log($"[Boss] Tip-off → heading to ({position.x:F1}, {position.z:F1})");
        }

        /// <summary>Fire alarm / phone call. Returns false while on cooldown.</summary>
        public bool ServerDistract(Vector3 position, float seconds, string announcement)
        {
            if (_brain == null || !DistractReady || _brain.State == BossState.Idle || _brain.State == BossState.Lecture)
                return false;
            _brain.Distract(position, seconds);
            _distractReadyAt.Value = ShiftNow + profile.distractCooldown;
            Debug.Log($"[Boss] Distracted: {announcement}");
            ServerAnnounce(announcement);
            return true;
        }

        public void ServerAnnounce(string text) => RpcAnnounce(text);

        private float _holdUntil;

        /// <summary>
        /// Host (tests/debug): teleport him, facing <paramref name="yaw"/>, and have him stand there watching for
        /// <paramref name="holdSeconds"/> before carrying on. His brain keeps running (he still sees and hears).
        /// </summary>
        public void ServerWarp(Vector3 position, float yaw, float holdSeconds = 0f)
        {
            if (!agent.enabled)
                return;
            agent.Warp(position);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            _lastSetDestination = new Vector3(float.MaxValue, 0f, 0f); // re-plan from here
            _holdUntil = Time.time + holdSeconds;
        }

        [ObserversRpc]
        private void RpcAnnounce(string text) => Announced?.Invoke(text);

        [ObserversRpc]
        private void RpcPoint() => characterAnimator?.PlayPoint();

        // ------------------------------------------------------------------ every client

        private void OnStateChanged(BossState previous, BossState next, bool asServer)
        {
            ApplyPose(next);
            StateChanged?.Invoke(next);
        }

        /// <summary>Editor: his vision cone (and the always-noticed circle) when the Boss is selected.</summary>
        private void OnDrawGizmosSelected()
        {
            if (profile == null)
                return;
            Vector3 eye = transform.position + Vector3.up * profile.eyeHeight;
            Gizmos.color = _state.Value == BossState.Confront ? Color.red : new Color(1f, 0.85f, 0.2f);
            float half = profile.visionAngle * 0.5f;
            Vector3 previous = eye + Quaternion.Euler(0f, -half, 0f) * transform.forward * profile.visionRange;
            Gizmos.DrawLine(eye, previous);
            for (int i = 1; i <= 16; i++)
            {
                Vector3 next = eye + Quaternion.Euler(0f, -half + profile.visionAngle * i / 16f, 0f) * transform.forward * profile.visionRange;
                Gizmos.DrawLine(previous, next);
                previous = next;
            }
            Gizmos.DrawLine(eye, previous);
            Gizmos.DrawWireSphere(transform.position, profile.nearSense);
        }

        private void ApplyPose(BossState state)
        {
            if (characterAnimator != null)
                characterAnimator.SetPose(state == BossState.Lecture ? PoseType.Talking : PoseType.Normal);
        }
    }
}
