using System.Collections.Generic;
using System.Linq;
using PaperPushers.Match;
using PaperPushers.Tasks;
using UnityEngine;

namespace PaperPushers.GameModes
{
    /// <summary>
    /// Slack Off (GDD §5): two teams race to complete forbidden tasks from their own Slacker Lists before 17:00.
    /// Tasks off your list can't be started during a match; completing one scores for your team (smaller team
    /// gets the odd-team bonus); contested tasks can be done once per rotation by either team.
    /// </summary>
    public class SlackOffMode : GameMode
    {
        [SerializeField] private AwardTracker awards;

        private MatchController _match;
        private int _rotation;
        private int _seed;

        private void OnEnable()
        {
            if (TaskSystem.Instance != null)
                Hook(TaskSystem.Instance);
        }

        private void Start()
        {
            if (TaskSystem.Instance != null)
                Hook(TaskSystem.Instance);
        }

        private void Hook(TaskSystem tasks)
        {
            tasks.StartFilter = (def, workers) => workers.All(w => ServerCanStartTask(def, w));
            tasks.CompletionScorer = ServerOnTaskCompleted;
        }

        private static bool InMatch(MatchController m) => m != null && (m.Phase == MatchPhase.Briefing || m.Phase == MatchPhase.Shift);

        public override void ServerBeginShift(MatchController match)
        {
            _match = match;
            TeamManager teams = TeamManager.Instance;
            teams?.ServerRebalanceIfNeeded();
            ScoreSystem.Instance?.ServerReset();
            awards?.ServerReset();
            _rotation = 0;
            _seed = match.ShiftNumber * 7919 + 17;
            Deal();
            if (teams != null)
            {
                teams.ServerPlayerAssigned -= OnPlayerAssigned;
                teams.ServerPlayerAssigned += OnPlayerAssigned;
            }
        }

        public override void ServerTick(MatchController match, float minutesOfDay)
        {
            if (ShiftClockMath.IsOver(minutesOfDay))
                return; // the shift is ending: no last-second rotation
            int rotation = SlackerListRules.RotationIndex(minutesOfDay, Definition.RotationHours);
            if (rotation != _rotation)
            {
                _rotation = rotation;
                Debug.Log($"[SlackOff] {ShiftClockMath.Format(minutesOfDay)} — Slacker Lists rotate");
                Deal();
            }
        }

        public override List<AwardRules.Award> ServerEndShift(MatchController match)
        {
            SlackerLists.Instance?.ServerStop();
            if (TeamManager.Instance != null)
                TeamManager.Instance.ServerPlayerAssigned -= OnPlayerAssigned;
            return awards != null ? awards.Compute() : new List<AwardRules.Award>();
        }

        public override bool ServerCanStartTask(TaskDefinition task, int clientId)
        {
            MatchController m = MatchController.Instance;
            if (!InMatch(m) || SlackerLists.Instance == null || !SlackerLists.Instance.ServerActive)
                return true; // lobby: free practice
            TeamId team = TeamManager.Instance != null ? TeamManager.Instance.TeamOf(clientId) : TeamId.None;
            return SlackerLists.Instance.ServerAllows(team, task.Id);
        }

        public override int ServerOnTaskCompleted(TaskInstance task, IReadOnlyList<int> contributors)
        {
            MatchController m = MatchController.Instance;
            TaskDefinition def = task.Definition;
            if (m == null || m.Phase != MatchPhase.Shift || !def.IsForbidden || contributors.Count == 0)
                return def.Points; // practice / briefing: no team score

            TeamManager teams = TeamManager.Instance;
            TeamId team = teams != null ? teams.TeamOf(contributors[0]) : TeamId.None;
            float multiplier = teams != null
                ? TeamRules.Multiplier(teams.Count(team), teams.Count(TeamRules.Other(team)), Definition.OddTeamBonus)
                : 1f;
            int points = ScoreRules.Points(def.Points, multiplier);
            ScoreSystem.Instance?.ServerAward(team, points, m.ShiftSeconds);
            SlackerLists.Instance?.ServerComplete(team, def.Id);
            foreach (int clientId in contributors)
                awards?.ServerRecordTask(clientId, def.Id);
            return points;
        }

        private void Deal()
        {
            List<string> pool = TaskSystem.Instance != null
                ? TaskSystem.Instance.AvailableTasks.Where(t => t != null && t.IsForbidden).Select(t => t.Id).ToList()
                : new List<string>();
            SlackerLists.Instance?.ServerDeal(pool, Definition.SlackerListSize, Definition.ContestedTasks, _seed + _rotation);
        }

        private void OnPlayerAssigned(int clientId, TeamId team) => SlackerLists.Instance?.ServerSendTo(clientId, team);
    }
}
