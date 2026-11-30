using System.Linq;
using System.Text;
using FishNet;
using PaperPushers.Match;
using PaperPushers.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace PaperPushers.UI
{
    /// <summary>
    /// Match HUD (P3.1–P3.5): clock, team scores, your team, your Slacker List, the briefing banner and the
    /// results panel. Reads synced match state only.
    /// </summary>
    public class MatchHud : MonoBehaviour
    {
        [SerializeField] private Text clockText;
        [SerializeField] private Text scoreText;
        [SerializeField] private Text teamText;
        [SerializeField] private Text listText;
        [SerializeField] private Text bannerText;
        [SerializeField] private GameObject resultsPanel;
        [SerializeField] private Text resultsText;

        /// <summary>Last text shown on the results panel (tests/bots).</summary>
        public static string LastResults { get; private set; } = "";

        private void LateUpdate()
        {
            MatchController match = MatchController.Instance;
            bool connected = InstanceFinder.IsClientStarted;
            MatchPhase phase = match != null && connected ? match.Phase : MatchPhase.Lobby;
            bool inMatch = phase == MatchPhase.Briefing || phase == MatchPhase.Shift;

            int myId = InstanceFinder.ClientManager != null && InstanceFinder.ClientManager.Connection != null
                ? InstanceFinder.ClientManager.Connection.ClientId : -1;
            TeamManager teams = TeamManager.Instance;
            TeamId myTeam = teams != null && connected ? teams.TeamOf(myId) : TeamId.None;

            Set(clockText, inMatch || phase == MatchPhase.Results, match != null ? (phase == MatchPhase.Briefing ? "09:00" : match.ClockText) : "");

            ScoreSystem scores = ScoreSystem.Instance;
            Set(scoreText, inMatch || phase == MatchPhase.Results, scores == null ? "" :
                $"<color=#4D8CF2>Accounts {scores.Score(TeamId.Accounts)}</color>    <color=#FA8C33>Marketing {scores.Score(TeamId.Marketing)}</color>");

            Set(teamText, connected && myTeam != TeamId.None,
                $"You: <color=#{ColorUtility.ToHtmlStringRGB(TeamManager.ColourOf(myTeam))}>{TeamManager.NameOf(myTeam).ToUpperInvariant()}</color>");

            Set(listText, inMatch && SlackerLists.LocalActive, ListText());

            string banner = phase switch
            {
                MatchPhase.Briefing => $"BRIEFING — you're on {TeamManager.NameOf(myTeam)}\nCheck your Slacker List.  Shift starts in {Mathf.CeilToInt(match.BriefingLeft)}…",
                _ => "",
            };
            Set(bannerText, banner.Length > 0, banner);

            bool results = phase == MatchPhase.Results && match != null;
            if (resultsPanel != null && resultsPanel.activeSelf != results)
                resultsPanel.SetActive(results);
            if (results && resultsText != null)
            {
                LastResults = ResultsText(match, scores);
                resultsText.text = LastResults;
            }
        }

        private static string ListText()
        {
            var sb = new StringBuilder("<b>SLACKER LIST</b>\n");
            foreach (string id in SlackerLists.LocalTasks)
                sb.Append("• ").Append(TaskName(id)).Append('\n');
            foreach (string id in SlackerLists.LocalContested)
                sb.Append("• ").Append(TaskName(id)).Append("  <i>(contested)</i>\n");
            if (SlackerLists.LocalTasks.Count == 0 && SlackerLists.LocalContested.Count == 0)
                sb.Append("<i>all done — wait for the next rotation</i>");
            return sb.ToString();
        }

        private static string TaskName(string id)
        {
            TaskDefinition def = TaskSystem.Instance?.AvailableTasks.FirstOrDefault(t => t != null && t.Id == id);
            return def != null ? $"{def.DisplayName} ({def.Points})" : id;
        }

        private static string ResultsText(MatchController match, ScoreSystem scores)
        {
            var sb = new StringBuilder();
            sb.Append("<size=46><b>17:00 — CLOCK-OUT!</b></size>\n\n");
            if (scores != null)
                sb.Append($"<color=#4D8CF2>Accounts {scores.Score(TeamId.Accounts)}</color>   vs   <color=#FA8C33>Marketing {scores.Score(TeamId.Marketing)}</color>\n");
            sb.Append(match.Winner == TeamId.None ? "<b>It's a draw!</b>\n\n" : $"<b>{TeamManager.NameOf(match.Winner)} win!</b>\n\n");
            foreach (AwardEntry a in match.Awards)
                sb.Append($"<b>{a.Title}</b>: {a.Winner}  <i>({a.Detail})</i>\n");
            sb.Append("\n<i>The host can play again from the lobby panel (Esc frees the mouse).</i>");
            return sb.ToString();
        }

        private static void Set(Text t, bool visible, string text)
        {
            if (t == null)
                return;
            if (t.enabled != visible)
                t.enabled = visible;
            if (visible && t.text != text)
                t.text = text;
        }
    }
}
