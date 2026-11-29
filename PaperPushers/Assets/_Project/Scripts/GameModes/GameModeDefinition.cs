using UnityEngine;

namespace PaperPushers.GameModes
{
    /// <summary>Tuning for a game mode (PLAN P3.3). Lives in Assets/_Project/Data/Modes.</summary>
    [CreateAssetMenu(menuName = "Paper Pushers/Game Mode Definition", fileName = "NewMode")]
    public class GameModeDefinition : ScriptableObject
    {
        [SerializeField] private string id = "slack_off";
        [SerializeField] private string displayName = "Slack Off";
        [Tooltip("Real seconds from 09:00 to 17:00.")]
        [Min(10f)] [SerializeField] private float shiftRealSeconds = 600f;
        [Min(0f)] [SerializeField] private float briefingSeconds = 5f;
        [Min(1)] [SerializeField] private int slackerListSize = 3;
        [Min(0)] [SerializeField] private int contestedTasks = 1;
        [Tooltip("Score multiplier for the smaller team when teams are uneven.")]
        [Min(1f)] [SerializeField] private float oddTeamBonus = 1.25f;
        [Tooltip("In-game hours between full Slacker List rotations.")]
        [Min(1)] [SerializeField] private int rotationHours = 2;

        public string Id => id;
        public string DisplayName => displayName;
        public float ShiftRealSeconds => shiftRealSeconds;
        public float BriefingSeconds => briefingSeconds;
        public int SlackerListSize => slackerListSize;
        public int ContestedTasks => contestedTasks;
        public float OddTeamBonus => oddTeamBonus;
        public int RotationHours => rotationHours;

        public static GameModeDefinition Create(string id, string displayName, float shiftRealSeconds, float briefingSeconds,
            int listSize, int contested, float oddTeamBonus, int rotationHours)
        {
            var d = CreateInstance<GameModeDefinition>();
            d.name = displayName;
            d.id = id;
            d.displayName = displayName;
            d.shiftRealSeconds = shiftRealSeconds;
            d.briefingSeconds = briefingSeconds;
            d.slackerListSize = listSize;
            d.contestedTasks = contested;
            d.oddTeamBonus = oddTeamBonus;
            d.rotationHours = rotationHours;
            return d;
        }
    }
}
