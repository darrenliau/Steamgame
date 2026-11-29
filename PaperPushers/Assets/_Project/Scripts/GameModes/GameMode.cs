using System.Collections.Generic;
using PaperPushers.Match;
using PaperPushers.Tasks;
using UnityEngine;

namespace PaperPushers.GameModes
{
    /// <summary>
    /// The rules plug-in (ARCHITECTURE.md §6.1): configures the shared systems for one mode. Adding a mode =
    /// a subclass + a <see cref="GameModeDefinition"/> asset. Host-only logic; lives on the Match object.
    /// </summary>
    public abstract class GameMode : MonoBehaviour
    {
        [SerializeField] private GameModeDefinition definition;

        public GameModeDefinition Definition => definition;

        /// <summary>Lobby → Briefing: reset and set up (teams, lists, scores).</summary>
        public abstract void ServerBeginShift(MatchController match);

        /// <summary>Every host frame during the shift.</summary>
        public abstract void ServerTick(MatchController match, float minutesOfDay);

        /// <summary>17:00 (or abort): tidy up and return the awards.</summary>
        public abstract List<AwardRules.Award> ServerEndShift(MatchController match);

        /// <summary>May this player start this task right now?</summary>
        public abstract bool ServerCanStartTask(TaskDefinition task, int clientId);

        /// <summary>A task finished: apply the rules. Returns the points awarded (shown to the players).</summary>
        public abstract int ServerOnTaskCompleted(TaskInstance task, IReadOnlyList<int> contributors);

        protected void SetDefinition(GameModeDefinition d) => definition = d;
    }
}
