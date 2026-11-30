using System;
using System.Collections.Generic;
using PaperPushers.AI;
using PaperPushers.Interaction;
using PaperPushers.Player;
using UnityEngine;

namespace PaperPushers.Tasks
{
    /// <summary>Kinds of place where task steps happen. Stations know nothing about specific tasks.</summary>
    public enum StationType
    {
        None = 0,
        Closet = 1,
        Desk = 2,
        Copier = 3,
        Microwave = 4,
        Fridge = 5,
        Reception = 6,
        Phone = 7,
        /// <summary>A team's drawer where stolen staplers are stashed (P7.1).</summary>
        Stash = 8,
        /// <summary>A team's desk cluster where smuggled pizza is delivered (P7.1).</summary>
        PizzaDrop = 9,
        /// <summary>A team's desk you can cover in sticky notes (P7.1).</summary>
        PrankDesk = 10,
        /// <summary>Somewhere to sit and eat the cake (P7.1).</summary>
        CakeTable = 11,
    }

    /// <summary>Whose station a task can be done at (stations may belong to a team).</summary>
    public enum StationTeamRule
    {
        Any = 0,
        /// <summary>Only at your own team's station (stash, pizza delivery).</summary>
        OwnTeam = 1,
        /// <summary>Only at the other team's station (sticky-note prank).</summary>
        RivalTeam = 2,
    }

    [Serializable]
    public class TaskStep
    {
        [SerializeField] private StationType station = StationType.Desk;
        [Tooltip("Item the player must bring (P2.3). Leave empty for none.")]
        [SerializeField] private ItemDefinition requiredItem;
        [Min(0.1f)]
        [SerializeField] private float holdDuration = 5f;
        [Min(1)]
        [SerializeField] private int playersRequired = 1;
        [Tooltip("Use up the required item when this step completes (e.g. the fish goes into the microwave).")]
        [SerializeField] private bool consumeItem = true;
        [Tooltip("Runs by itself once reached (e.g. 'microwaving' for 10 s) — no players needed.")]
        [SerializeField] private bool automatic;

        public StationType Station => station;
        public ItemDefinition RequiredItem => requiredItem;
        public float HoldDuration => holdDuration;
        public int PlayersRequired => playersRequired;
        public bool ConsumeItem => consumeItem;
        public bool Automatic => automatic;

        public TaskStep() { }

        public TaskStep(StationType station, float holdDuration, int playersRequired = 1, ItemDefinition requiredItem = null,
            bool consumeItem = true, bool automatic = false)
        {
            this.station = station;
            this.holdDuration = holdDuration;
            this.playersRequired = playersRequired;
            this.requiredItem = requiredItem;
            this.consumeItem = consumeItem;
            this.automatic = automatic;
        }
    }

    [Serializable]
    public struct NoiseProfile
    {
        public NoiseType type;
        [Range(0f, 1f)] public float loudness;
        [Tooltip("Seconds between noises while the task is being worked on.")]
        [Min(0.1f)] public float interval;

        public bool IsSilent => loudness <= 0f;

        public NoiseProfile(NoiseType type, float loudness, float interval)
        {
            this.type = type;
            this.loudness = loudness;
            this.interval = interval;
        }
    }

    /// <summary>
    /// What a task is (ARCHITECTURE.md §6.2). Tasks are data: "Power Nap" and "Microwave Fish" are the same
    /// code with different assets in Assets/_Project/Data/Tasks.
    /// </summary>
    [CreateAssetMenu(menuName = "Paper Pushers/Task Definition", fileName = "NewTask")]
    public class TaskDefinition : ScriptableObject
    {
        [SerializeField] private string id = "new_task";
        [SerializeField] private string displayName = "New Task";
        [Min(0)]
        [SerializeField] private int points = 10;
        [Tooltip("Slack Off: forbidden tasks score Slack Points and get you in trouble if the Boss sees.")]
        [SerializeField] private bool isForbidden = true;
        [SerializeField] private TaskStep[] steps = { new TaskStep() };
        [SerializeField] private NoiseProfile noise;
        [Tooltip("Pose everyone sees while a player works on this task.")]
        [SerializeField] private PoseType workPose = PoseType.Normal;
        [Tooltip("Optional networked prefab spawned at the station when the task completes (e.g. a stink cloud).")]
        [SerializeField] private FishNet.Object.NetworkObject completionEffect;

        public FishNet.Object.NetworkObject CompletionEffect => completionEffect;

        public string Id => id;
        public string DisplayName => displayName;
        public int Points => points;
        public bool IsForbidden => isForbidden;
        public IReadOnlyList<TaskStep> Steps => steps;
        public NoiseProfile Noise => noise;
        public PoseType WorkPose => workPose;

        /// <summary>Checks the definition is usable. Returns true if valid; problems are added to <paramref name="errors"/>.</summary>
        public bool Validate(List<string> errors)
        {
            int before = errors.Count;
            string who = string.IsNullOrEmpty(name) ? id : name;
            if (string.IsNullOrWhiteSpace(id))
                errors.Add($"{who}: id is empty");
            if (string.IsNullOrWhiteSpace(displayName))
                errors.Add($"{who}: display name is empty");
            if (points < 0)
                errors.Add($"{who}: points must be ≥ 0");
            if (steps == null || steps.Length == 0)
            {
                errors.Add($"{who}: needs at least one step");
            }
            else
            {
                for (int i = 0; i < steps.Length; i++)
                {
                    TaskStep s = steps[i];
                    if (s == null)
                    {
                        errors.Add($"{who}: step {i + 1} is missing");
                        continue;
                    }
                    if (s.Station == StationType.None)
                        errors.Add($"{who}: step {i + 1} has no station");
                    if (s.HoldDuration <= 0f)
                        errors.Add($"{who}: step {i + 1} hold duration must be > 0");
                    if (s.PlayersRequired < 1)
                        errors.Add($"{who}: step {i + 1} needs at least 1 player");
                    if (s.Automatic && i == 0)
                        errors.Add($"{who}: the first step can't be automatic (someone has to start the task)");
                    if (s.Automatic && s.RequiredItem != null)
                        errors.Add($"{who}: step {i + 1} is automatic, so it can't require an item");
                }
            }
            if (!noise.IsSilent && noise.interval <= 0f)
                errors.Add($"{who}: noise interval must be > 0");
            return errors.Count == before;
        }

        /// <summary>Build a definition in code (tests, prototypes).</summary>
        public static TaskDefinition Create(string id, string displayName, int points, bool isForbidden,
            NoiseProfile noise, PoseType workPose, params TaskStep[] steps)
        {
            TaskDefinition def = CreateInstance<TaskDefinition>();
            def.name = displayName;
            def.id = id;
            def.displayName = displayName;
            def.points = points;
            def.isForbidden = isForbidden;
            def.noise = noise;
            def.workPose = workPose;
            def.steps = steps;
            return def;
        }

        /// <summary>Editor/tests: set the completion effect on a code-built definition.</summary>
        public TaskDefinition WithCompletionEffect(FishNet.Object.NetworkObject effect)
        {
            completionEffect = effect;
            return this;
        }

        [Tooltip("Whose station this can be done at (team-owned stations, P7.1).")]
        [SerializeField] private StationTeamRule stationTeam = StationTeamRule.Any;
        [Tooltip("The required item must belong to the other team (stealing their stapler).")]
        [SerializeField] private bool itemFromRival;

        public StationTeamRule StationTeam => stationTeam;
        public bool ItemFromRival => itemFromRival;

        [Tooltip("Always dealt as a contested task (both teams race for it — the one cake).")]
        [SerializeField] private bool alwaysContested;
        public bool AlwaysContested => alwaysContested;

        public TaskDefinition AsContested()
        {
            alwaysContested = true;
            return this;
        }

        public TaskDefinition WithTeamRules(StationTeamRule station, bool rivalItem = false)
        {
            stationTeam = station;
            itemFromRival = rivalItem;
            return this;
        }

        /// <summary>Pure rule: may a worker on <paramref name="workerTeam"/> do this task at a station owned by
        /// <paramref name="stationOwner"/>, carrying an item from <paramref name="itemTeam"/>? (None = no team.)</summary>
        public static bool TeamRulesAllow(StationTeamRule rule, bool rivalItem, Match.TeamId workerTeam, Match.TeamId stationOwner, Match.TeamId itemTeam)
        {
            if (rule == StationTeamRule.OwnTeam && (workerTeam == Match.TeamId.None || stationOwner != workerTeam))
                return false;
            if (rule == StationTeamRule.RivalTeam && (workerTeam == Match.TeamId.None || stationOwner == workerTeam || stationOwner == Match.TeamId.None))
                return false;
            if (rivalItem && (workerTeam == Match.TeamId.None || itemTeam == Match.TeamId.None || itemTeam == workerTeam))
                return false;
            return true;
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            var errors = new List<string>();
            if (!Validate(errors))
                Debug.LogWarning($"[Tasks] {string.Join("; ", errors)}", this);
        }
#endif
    }
}
