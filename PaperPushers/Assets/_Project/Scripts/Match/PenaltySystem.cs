using System;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using PaperPushers.AI;
using PaperPushers.Interaction;
using PaperPushers.Player;
using PaperPushers.Tasks;
using UnityEngine;

namespace PaperPushers.Match
{
    /// <summary>What every client is told when the Boss catches someone.</summary>
    public readonly struct CatchReport
    {
        public readonly int ClientId;
        public readonly string Name;
        public readonly string Reason;
        public readonly TeamId Team;
        public readonly int PointsLost;
        public readonly int Warnings;
        public readonly int WarningsForHr;
        public readonly bool SentToHr;

        public CatchReport(int clientId, string name, string reason, TeamId team, int pointsLost, int warnings, int warningsForHr, bool sentToHr)
        {
            ClientId = clientId;
            Name = name;
            Reason = reason;
            Team = team;
            PointsLost = pointsLost;
            Warnings = warnings;
            WarningsForHr = warningsForHr;
            SentToHr = sentToHr;
        }
    }

    /// <summary>
    /// Getting caught (PLAN P4.3; ARCHITECTURE §6.6): the team loses the task's points, the player gets a warning and
    /// their half-finished task is reset (contraband is confiscated); the third warning means the HR meeting —
    /// teleported to the Boss's office and frozen. Also owns the snitch cooldowns and false-tip warnings (P4.5).
    /// Lives on the Match object; host writes, everyone hears about it.
    /// </summary>
    public class PenaltySystem : NetworkBehaviour
    {
        [SerializeField] private BossProfile profile;
        [Tooltip("Where the HR meeting happens (in the Boss's office).")]
        [SerializeField] private Transform hrSpot;
        [SerializeField] private AwardTracker awards;

        /// <summary>Shift-seconds when each team's phone works again.</summary>
        private readonly SyncDictionary<TeamId, float> _snitchReadyAt = new SyncDictionary<TeamId, float>();

        public static PenaltySystem Instance { get; private set; }

        /// <summary>Every client: someone got caught (UI banner, bots).</summary>
        public static event Action<CatchReport> Caught;
        /// <summary>Every client: a false tip, the HR meeting starting… (UI banner).</summary>
        public static event Action<string> Announced;

        public BossProfile Profile => profile;
        private static float Now => MatchController.Instance != null ? MatchController.Instance.ShiftSeconds : 0f;

        private void Awake() => Instance = this;

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            if (MatchController.Instance != null)
                MatchController.Instance.PhaseChanged += OnPhaseChanged;
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            if (MatchController.Instance != null)
                MatchController.Instance.PhaseChanged -= OnPhaseChanged;
        }

        private void OnPhaseChanged(MatchPhase phase)
        {
            if (phase != MatchPhase.Briefing)
                return;
            // New shift: clean slates.
            _snitchReadyAt.Clear();
            foreach (PlayerDiscipline d in FindObjectsByType<PlayerDiscipline>())
                d.ServerResetWarnings();
        }

        // ------------------------------------------------------------------ snitching (P4.5)

        public bool SnitchReady(TeamId team) => !_snitchReadyAt.TryGetValue(team, out float t) || PenaltyRules.Ready(t, Now);
        public float SnitchSecondsLeft(TeamId team) => _snitchReadyAt.TryGetValue(team, out float t) ? Mathf.Max(0f, t - Now) : 0f;

        public void ServerStartSnitchCooldown(TeamId team)
        {
            if (team != TeamId.None)
                _snitchReadyAt[team] = Now + profile.snitchCooldown;
        }

        /// <summary>Nobody on the other team was slacking: the snitch's team gets the warning instead.</summary>
        public void ServerFalseTip(PlayerController snitch)
        {
            TeamId team = TeamOf(snitch);
            ScoreSystem.Instance?.ServerWarn(team);
            string name = NameOf(snitch);
            Debug.Log($"[Boss] False tip from {name} — {TeamManager.NameOf(team)} gets a warning");
            Warn(snitch, $"False tip! {TeamManager.NameOf(team)} gets a warning ({name})");
        }

        // ------------------------------------------------------------------ catching (P4.3)

        /// <summary>Host: the Boss reached <paramref name="victim"/>. <paramref name="task"/> is the forbidden task they were doing (or null).</summary>
        public void ServerCatch(PlayerController victim, string reason, TaskDefinition task)
        {
            if (victim == null)
                return;
            int clientId = victim.OwnerId;
            TeamId team = TeamOf(victim);
            bool scoring = MatchController.Instance != null && MatchController.Instance.Phase == MatchPhase.Shift;

            // Whatever they were up to is ruined.
            var interactor = victim.GetComponent<Interactor>();
            if (interactor != null && interactor.ServerHoldTarget is TaskStation station)
            {
                interactor.ServerEndHold();
                TaskSystem.Instance?.ServerCancel(station);
            }
            var carry = victim.GetComponent<CarrySystem>();
            if (carry != null && carry.IsCarrying && carry.Held != null && carry.Held.Definition != null &&
                carry.Held.Definition.Has(ItemFlags.Contraband))
                carry.Held.ServerConsume(); // confiscated

            int lost = 0;
            if (scoring)
            {
                int points = PenaltyRules.PointsLost(task != null ? task.Points : 0, profile.defaultPenaltyPoints);
                lost = ScoreSystem.Instance != null ? ScoreSystem.Instance.ServerDeduct(team, points) : 0;
                ScoreSystem.Instance?.ServerWarn(team);
            }

            var discipline = victim.GetComponent<PlayerDiscipline>();
            int warnings = discipline != null ? discipline.ServerAddWarning() : 1;
            if (scoring)
                awards?.ServerRecordWarning(clientId);
            bool hr = PenaltyRules.SendsToHr(warnings, profile.warningsForHr);
            if (discipline != null)
            {
                if (hr)
                    SendToHr(discipline);
                else
                    discipline.ServerLock(profile.lectureSeconds, profile.immunitySeconds);
            }

            string name = NameOf(victim);
            string why = string.IsNullOrEmpty(reason) ? "slacking off" : reason;
            Debug.Log($"[Boss] Caught {name} ({why}) — {TeamManager.NameOf(team)} -{lost}, warning {warnings}/{profile.warningsForHr}{(hr ? " → HR" : string.Empty)}");
            RpcCaught(clientId, name, why, team, lost, warnings, profile.warningsForHr, hr);
        }

        /// <summary>A warning without a catch (false tip). Can still mean HR.</summary>
        private void Warn(PlayerController player, string announcement)
        {
            var discipline = player.GetComponent<PlayerDiscipline>();
            int warnings = discipline != null ? discipline.ServerAddWarning() : 1;
            awards?.ServerRecordWarning(player.OwnerId);
            if (discipline != null && PenaltyRules.SendsToHr(warnings, profile.warningsForHr))
            {
                SendToHr(discipline);
                announcement += $" — {NameOf(player)} is off to HR";
            }
            RpcAnnounce(announcement);
        }

        private void SendToHr(PlayerDiscipline discipline)
        {
            Vector3 position = hrSpot != null ? hrSpot.position : Vector3.zero;
            float yaw = hrSpot != null ? hrSpot.eulerAngles.y : 0f;
            discipline.GetComponent<LookBusy>()?.ServerSetBusy(false);
            discipline.ServerSendToHr(position, yaw, profile.hrSeconds, profile.immunitySeconds);
        }

        [ObserversRpc]
        private void RpcCaught(int clientId, string name, string reason, TeamId team, int pointsLost, int warnings, int limit, bool hr) =>
            Caught?.Invoke(new CatchReport(clientId, name, reason, team, pointsLost, warnings, limit, hr));

        [ObserversRpc]
        private void RpcAnnounce(string text) => Announced?.Invoke(text);

        // ------------------------------------------------------------------ helpers

        private static TeamId TeamOf(PlayerController p) =>
            TeamManager.Instance != null && p != null ? TeamManager.Instance.TeamOf(p.OwnerId) : TeamId.None;

        private static string NameOf(PlayerController p)
        {
            var id = p != null ? p.GetComponent<PlayerIdentity>() : null;
            return id != null && !string.IsNullOrEmpty(id.DisplayName) ? id.DisplayName : $"Worker #{(p != null ? p.OwnerId : -1)}";
        }
    }
}
