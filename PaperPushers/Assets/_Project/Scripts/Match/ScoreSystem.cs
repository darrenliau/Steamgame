using System;
using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

namespace PaperPushers.Match
{
    /// <summary>Team scores and warnings (PLAN P3.3), synced to everyone. Host writes.</summary>
    public class ScoreSystem : NetworkBehaviour
    {
        private readonly SyncDictionary<TeamId, int> _scores = new SyncDictionary<TeamId, int>();
        private readonly SyncDictionary<TeamId, int> _warnings = new SyncDictionary<TeamId, int>();
        private readonly Dictionary<TeamId, float> _lastCompletion = new Dictionary<TeamId, float>();

        public static ScoreSystem Instance { get; private set; }

        /// <summary>Raised on every client when a score changes.</summary>
        public event Action ScoresChanged;

        private void Awake()
        {
            Instance = this;
            _scores.OnChange += (_, __, ___, ____) => ScoresChanged?.Invoke();
            _warnings.OnChange += (_, __, ___, ____) => ScoresChanged?.Invoke();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        public int Score(TeamId t) => _scores.TryGetValue(t, out int s) ? s : 0;
        public int Warnings(TeamId t) => _warnings.TryGetValue(t, out int w) ? w : 0;
        public float LastCompletion(TeamId t) => _lastCompletion.TryGetValue(t, out float s) ? s : float.MaxValue;

        public void ServerReset()
        {
            _scores[TeamId.Accounts] = 0;
            _scores[TeamId.Marketing] = 0;
            _warnings[TeamId.Accounts] = 0;
            _warnings[TeamId.Marketing] = 0;
            _lastCompletion.Clear();
        }

        /// <summary>Host: add points to a team; <paramref name="shiftSeconds"/> is when (for the tiebreaker).</summary>
        public void ServerAward(TeamId team, int points, float shiftSeconds)
        {
            if (team == TeamId.None)
                return;
            _scores[team] = Score(team) + points;
            _lastCompletion[team] = shiftSeconds;
            Debug.Log($"[Score] {TeamManager.NameOf(team)} +{points} → {Score(team)}");
        }

        /// <summary>Host: the Boss caught one of this team's players (P4.3). Never below zero. Returns the points actually lost.</summary>
        public int ServerDeduct(TeamId team, int points)
        {
            if (team == TeamId.None || points <= 0)
                return 0;
            int before = Score(team);
            _scores[team] = PenaltyRules.Deduct(before, points);
            Debug.Log($"[Score] {TeamManager.NameOf(team)} -{before - Score(team)} → {Score(team)}");
            return before - Score(team);
        }

        /// <summary>Host: a warning for a team (Boss, P4.3).</summary>
        public void ServerWarn(TeamId team) => _warnings[team] = Warnings(team) + 1;

        public TeamId ComputeWinner() =>
            ScoreRules.Winner(
                new ScoreRules.TeamResult(TeamId.Accounts, Score(TeamId.Accounts), Warnings(TeamId.Accounts), LastCompletion(TeamId.Accounts)),
                new ScoreRules.TeamResult(TeamId.Marketing, Score(TeamId.Marketing), Warnings(TeamId.Marketing), LastCompletion(TeamId.Marketing)));
    }
}
