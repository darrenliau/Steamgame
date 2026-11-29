using System;
using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using PaperPushers.Diagnostics;
using PaperPushers.GameModes;
using UnityEngine;

namespace PaperPushers.Match
{
    [Serializable]
    public struct AwardEntry
    {
        public string Title;
        public string Winner;
        public string Detail;
    }

    /// <summary>
    /// The match (PLAN P3.1): Lobby → Briefing → Shift (09:00–17:00) → Results → Lobby. Host-driven; phase,
    /// clock, winner and awards are synced. Rules come from the <see cref="GameMode"/> on the same object.
    /// Clients extrapolate the clock between syncs so it ticks smoothly and agrees everywhere.
    /// </summary>
    public class MatchController : NetworkBehaviour
    {
        [SerializeField] private GameMode gameMode;
        [SerializeField] private float clockSyncInterval = 0.25f;

        private readonly SyncVar<MatchPhase> _phase = new SyncVar<MatchPhase>(MatchPhase.Lobby);
        private readonly SyncVar<float> _elapsed = new SyncVar<float>(0f);       // real seconds into the shift
        private readonly SyncVar<float> _length = new SyncVar<float>(600f);      // real seconds 09:00→17:00
        private readonly SyncVar<float> _briefingLeft = new SyncVar<float>(0f);
        private readonly SyncVar<TeamId> _winner = new SyncVar<TeamId>(TeamId.None);
        private readonly SyncVar<int> _shiftNumber = new SyncVar<int>(0);
        private readonly SyncList<AwardEntry> _awards = new SyncList<AwardEntry>();

        public static MatchController Instance { get; private set; }

        /// <summary>Every client (and host): the phase changed.</summary>
        public event Action<MatchPhase> PhaseChanged;
        /// <summary>Every client (and host): the in-game hour ticked over during a shift (e.g. 10 for 10:00).</summary>
        public event Action<int> HourChanged;

        public MatchPhase Phase => _phase.Value;
        public GameMode Mode => gameMode;
        public TeamId Winner => _winner.Value;
        public int ShiftNumber => _shiftNumber.Value;
        public IReadOnlyList<AwardEntry> Awards => _awards;
        public float ShiftLength => _length.Value;
        public float BriefingLeft => _briefingLeft.Value;

        /// <summary>Real seconds into the shift (extrapolated on clients between syncs).</summary>
        public float ShiftSeconds => _phase.Value == MatchPhase.Shift
            ? (IsServerInitialized ? _serverElapsed : Mathf.Min(_length.Value, _elapsed.Value + (Time.time - _lastSyncTime)))
            : _phase.Value == MatchPhase.Results ? _length.Value : 0f;

        public float ClockMinutes => ShiftClockMath.MinutesOfDay(ShiftSeconds, _length.Value);
        public string ClockText => ShiftClockMath.Format(ClockMinutes);

        private float _lastSyncTime;
        private float _serverElapsed;
        private float _nextClockSync;
        private int _lastHour = -1;

        private void Awake()
        {
            Instance = this;
            _phase.OnChange += (prev, next, asServer) =>
            {
                if (asServer && IsClientInitialized)
                    return; // host: fire once (client side)
                Debug.Log($"[Match] Phase → {next}");
                _lastHour = -1;
                PhaseChanged?.Invoke(next);
            };
            _elapsed.OnChange += (_, __, ___) => _lastSyncTime = Time.time;
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        // ------------------------------------------------------------------ host API

        /// <summary>Host: start a shift (Lobby → Briefing). <paramref name="lengthOverride"/> in real seconds (tests).</summary>
        public bool ServerStartShift(float lengthOverride = -1f)
        {
            if (!IsServerInitialized || !MatchFlow.CanMove(Phase, MatchPhase.Briefing) || gameMode == null)
                return false;
            GameModeDefinition def = gameMode.Definition;
            float length = lengthOverride > 0f ? lengthOverride : LaunchArgs.GetFloat("-shiftSeconds", def.ShiftRealSeconds);
            _length.Value = Mathf.Max(5f, length);
            _elapsed.Value = 0f;
            _serverElapsed = 0f;
            _winner.Value = TeamId.None;
            _awards.Clear();
            _shiftNumber.Value++;
            _briefingLeft.Value = def.BriefingSeconds;
            gameMode.ServerBeginShift(this);
            _phase.Value = MatchPhase.Briefing;
            Debug.Log($"[Match] Shift #{_shiftNumber.Value} starting: {def.DisplayName}, {_length.Value:F0} s");
            return true;
        }

        /// <summary>Host: end the shift now (17:00) → Results.</summary>
        public void ServerEndShift()
        {
            if (!IsServerInitialized || !MatchFlow.CanMove(Phase, MatchPhase.Results))
                return;
            _elapsed.Value = _length.Value;
            _serverElapsed = _length.Value;
            _winner.Value = ScoreSystem.Instance != null ? ScoreSystem.Instance.ComputeWinner() : TeamId.None;
            _awards.Clear();
            foreach (AwardRules.Award a in gameMode.ServerEndShift(this))
                _awards.Add(new AwardEntry { Title = a.Title, Winner = a.Winner, Detail = a.Detail });
            _phase.Value = MatchPhase.Results;
            ScoreSystem s = ScoreSystem.Instance;
            Debug.Log($"[Match] 17:00 — results: Accounts {s?.Score(TeamId.Accounts)} v Marketing {s?.Score(TeamId.Marketing)}, winner {TeamManager.NameOf(_winner.Value)}");
        }

        /// <summary>Host: Results → Lobby (and abort from anywhere).</summary>
        public void ServerBackToLobby()
        {
            if (!IsServerInitialized || !MatchFlow.CanMove(Phase, MatchPhase.Lobby))
                return;
            if (Phase != MatchPhase.Results)
                gameMode?.ServerEndShift(this);
            _phase.Value = MatchPhase.Lobby;
        }

        // ------------------------------------------------------------------ loop

        private void Update()
        {
            if (IsServerInitialized)
                ServerTick(Time.deltaTime);

            // Every client: hour ticks (clock is extrapolated, so this is smooth and agrees across clients).
            if (Phase == MatchPhase.Shift)
            {
                int hour = ShiftClockMath.Hour(ClockMinutes);
                if (hour != _lastHour)
                {
                    if (_lastHour >= 0)
                        HourChanged?.Invoke(hour);
                    _lastHour = hour;
                }
            }
        }

        private void ServerTick(float dt)
        {
            switch (Phase)
            {
                case MatchPhase.Briefing:
                    _briefingLeft.Value = Mathf.Max(0f, _briefingLeft.Value - dt);
                    if (_briefingLeft.Value <= 0f)
                    {
                        _elapsed.Value = 0f;
                        _serverElapsed = 0f;
                        _phase.Value = MatchPhase.Shift;
                    }
                    break;

                case MatchPhase.Shift:
                    _serverElapsed = Mathf.Min(_length.Value, _serverElapsed + dt);
                    float elapsed = _serverElapsed;
                    bool over = ShiftClockMath.IsOver(ShiftClockMath.MinutesOfDay(elapsed, _length.Value));
                    if (Time.time >= _nextClockSync || over)
                    {
                        _nextClockSync = Time.time + clockSyncInterval; // don't send the clock every frame
                        _elapsed.Value = elapsed;
                    }
                    gameMode.ServerTick(this, ShiftClockMath.MinutesOfDay(elapsed, _length.Value));
                    if (over)
                        ServerEndShift();
                    break;
            }
        }
    }
}
