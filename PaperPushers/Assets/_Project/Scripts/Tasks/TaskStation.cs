using System;
using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using PaperPushers.Interaction;
using PaperPushers.Player;
using UnityEngine;

namespace PaperPushers.Tasks
{
    /// <summary>
    /// A place in the level where task steps happen (closet, copier, microwave…). Hold E to work here.
    /// Knows nothing about specific tasks: it reports which players worked on it this frame to the
    /// <see cref="TaskSystem"/>, and shows the synced progress the host gives it.
    /// </summary>
    public class TaskStation : NetworkBehaviour, IInteractable
    {
        [SerializeField] private StationType stationType = StationType.Desk;
        [SerializeField] private string displayName = "Station";
        [Tooltip("The team this station belongs to (team desks, stashes). None = shared.")]
        [SerializeField] private Match.TeamId owner = Match.TeamId.None;

        public Match.TeamId Owner => owner;

        // Synced display state so every client can show the progress bar.
        private readonly SyncVar<string> _taskName = new SyncVar<string>(string.Empty);
        private readonly SyncVar<float> _progress = new SyncVar<float>(0f);
        private readonly SyncVar<int> _workers = new SyncVar<int>(0);
        /// <summary>An automatic step (e.g. microwaving) is running here: nothing for players to do.</summary>
        private readonly SyncVar<bool> _busy = new SyncVar<bool>(false);

        // Host only.
        private readonly HashSet<Interactor> _holders = new HashSet<Interactor>();
        private readonly HashSet<int> _workersThisFrame = new HashSet<int>();
        private bool _waitForRelease; // after completing, don't restart until everyone lets go of E

        public StationType Type => stationType;
        public string DisplayName => displayName;
        /// <summary>Name of the task in progress here (empty if none).</summary>
        public string TaskName => _taskName.Value;
        public float Progress01 => _progress.Value;
        public int WorkerCount => _workers.Value;
        public bool IsBusy => _busy.Value;
        /// <summary>The task started (or startable) here — the Boss checks if it's forbidden.</summary>
        public TaskDefinition CurrentTaskDefinition => CurrentTask();

        /// <summary>The item players must carry to work here (from the task's first hands-on step at this kind of station).</summary>
        public ItemDefinition RequiredItem
        {
            get
            {
                TaskDefinition def = CurrentTask();
                if (def == null)
                    return null;
                foreach (TaskStep s in def.Steps)
                {
                    if (s.Station == stationType && !s.Automatic)
                        return s.RequiredItem;
                }
                return null;
            }
        }

        /// <summary>Raised on every client (and host) when the synced display changes. UI listens.</summary>
        public event Action DisplayChanged;

        /// <summary>Raised on the client whose player completed a task here: (task name, points).</summary>
        public static event Action<string, int> LocalTaskCompleted;

        /// <summary>Raised on every client for each player who just completed a task (animation listens).</summary>
        public static event Action<GameObject> Celebrated;

        private void Awake()
        {
            _taskName.OnChange += (_, __, ___) => DisplayChanged?.Invoke();
            _progress.OnChange += (_, __, ___) => DisplayChanged?.Invoke();
            _workers.OnChange += (_, __, ___) => DisplayChanged?.Invoke();
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            foreach (Interactor i in _holders)
                SetPose(i, PoseType.Normal);
            _holders.Clear();
            _workersThisFrame.Clear();
            TaskSystem.Instance?.ServerStationStopped(this);
        }

        // ------------------------------------------------------------------ IInteractable

        public InteractionKind Kind => InteractionKind.Hold;

        public bool CanInteract(Interactor who) => CurrentTask() != null && !IsBusy && OnSlackerList(who) && HasRequiredItem(who) && TeamRulesOk(who);

        /// <summary>P7.1: your own stash / the rival's desk / the other team's stapler.</summary>
        private bool TeamRulesOk(Interactor who)
        {
            TaskDefinition def = CurrentTask();
            if (def == null || (def.StationTeam == StationTeamRule.Any && !def.ItemFromRival))
                return true;
            Match.TeamId team = Match.TeamManager.Instance != null && who != null ? Match.TeamManager.Instance.TeamOf(who.OwnerId) : Match.TeamId.None;
            CarrySystem carry = who != null ? who.GetComponent<CarrySystem>() : null;
            Match.TeamId itemTeam = carry != null && carry.Held != null ? carry.Held.HomeTeam : Match.TeamId.None;
            return TaskDefinition.TeamRulesAllow(def.StationTeam, def.ItemFromRival, team, owner, itemTeam);
        }

        /// <summary>
        /// During a match only tasks on your team's Slacker List (or contested) can be started. The host checks the
        /// player's own team (it validates everyone); clients check the list they were sent.
        /// </summary>
        private bool OnSlackerList(Interactor who)
        {
            TaskDefinition def = CurrentTask();
            if (def == null || TaskSystem.Instance?.InstanceAt(this) != null)
                return true; // already started here: anyone can help finish it
            Match.SlackerLists lists = Match.SlackerLists.Instance;
            if (IsServerInitialized && lists != null)
            {
                Match.TeamId team = Match.TeamManager.Instance != null && who != null
                    ? Match.TeamManager.Instance.TeamOf(who.OwnerId) : Match.TeamId.None;
                return lists.ServerAllows(team, def.Id);
            }
            return Match.SlackerLists.LocalAllows(def.Id);
        }

        public string GetPrompt(Interactor who)
        {
            TaskDefinition def = CurrentTask();
            if (def == null)
                return displayName;
            if (!OnSlackerList(who))
                return $"{def.DisplayName} (not on your Slacker List)";
            if (IsBusy)
                return $"{def.DisplayName} (in progress…)";
            ItemDefinition need = RequiredItem;
            if (need != null && !HasRequiredItem(who))
                return $"{def.DisplayName} (needs {(def.ItemFromRival ? "the other team's " : "")}{need.DisplayName})";
            if (!TeamRulesOk(who))
            {
                Match.TeamId team = Match.TeamManager.Instance != null && who != null ? Match.TeamManager.Instance.TeamOf(who.OwnerId) : Match.TeamId.None;
                bool stationOk = TaskDefinition.TeamRulesAllow(def.StationTeam, false, team, owner, Match.TeamId.None);
                if (!stationOk && def.StationTeam == StationTeamRule.OwnTeam)
                    return $"{def.DisplayName} (at your own team's {displayName})";
                if (!stationOk && def.StationTeam == StationTeamRule.RivalTeam)
                    return $"{def.DisplayName} (only at the other team's desk)";
                return $"{def.DisplayName} (bring the other team's {need?.DisplayName ?? "item"}, not yours)";
            }
            return def.DisplayName;
        }

        private bool HasRequiredItem(Interactor who)
        {
            ItemDefinition need = RequiredItem;
            if (need == null)
                return true;
            CarrySystem carry = who != null ? who.GetComponent<CarrySystem>() : null;
            return carry != null && carry.IsCarrying && carry.Held.Definition == need;
        }

        public bool TryGetProgress(Interactor who, out float progress01)
        {
            progress01 = _progress.Value;
            return true;
        }

        public void ServerInteract(Interactor who) { }

        public void ServerHoldBegin(Interactor who)
        {
            _holders.Add(who);
            if (!_waitForRelease)
                SetPose(who, CurrentTask()?.WorkPose ?? PoseType.Normal);
        }

        public void ServerHoldTick(Interactor who, float deltaTime)
        {
            if (!_waitForRelease)
                _workersThisFrame.Add(who.OwnerId);
        }

        public void ServerHoldEnd(Interactor who)
        {
            _holders.Remove(who);
            SetPose(who, PoseType.Normal);
            if (_holders.Count == 0)
                _waitForRelease = false;
        }

        // ------------------------------------------------------------------ host

        private void LateUpdate()
        {
            if (!IsServerInitialized || TaskSystem.Instance == null)
                return;
            if (_workersThisFrame.Count > 0)
            {
                TaskStep finished = TaskSystem.Instance.ServerWork(this, _workersThisFrame, Time.deltaTime);
                if (finished != null && finished.RequiredItem != null && finished.ConsumeItem)
                    ConsumeRequiredItem(finished.RequiredItem);
            }
            else
            {
                TaskSystem.Instance.ServerIdle(this, Time.deltaTime);
            }
            _workersThisFrame.Clear();

            TaskInstance bound = TaskSystem.Instance.InstanceAt(this);
            bool busy = bound != null && bound.IsAutomaticStep;
            if (_busy.Value != busy)
                _busy.Value = busy;
        }

        /// <summary>The step used its item (e.g. the fish goes into the microwave): take it from a worker.</summary>
        private void ConsumeRequiredItem(ItemDefinition item)
        {
            foreach (Interactor i in _holders)
            {
                CarrySystem carry = i != null ? i.GetComponent<CarrySystem>() : null;
                if (carry != null && carry.Held != null && carry.Held.Definition == item)
                {
                    carry.Held.ServerConsume();
                    return;
                }
            }
        }

        /// <summary>Host: update what everyone sees on this station's progress bar.</summary>
        internal void ServerShow(string taskName, float progress01, int workers)
        {
            string name = taskName ?? string.Empty;
            if (_taskName.Value != name)
                _taskName.Value = name;
            // Don't flood the network with tiny changes; always send 0 and 1 exactly.
            if (Mathf.Abs(_progress.Value - progress01) >= 0.01f || progress01 <= 0f || progress01 >= 1f)
            {
                if (!Mathf.Approximately(_progress.Value, progress01))
                    _progress.Value = progress01;
            }
            if (_workers.Value != workers)
                _workers.Value = workers;
        }

        /// <summary>Host: a task finished here. Tell the contributors and stand everyone up.</summary>
        internal void ServerNotifyCompleted(TaskInstance task)
        {
            _waitForRelease = _holders.Count > 0;
            foreach (Interactor i in _holders)
                SetPose(i, PoseType.Normal);

            foreach (int clientId in task.Contributors)
            {
                if (!NetworkManager.ServerManager.Clients.TryGetValue(clientId, out NetworkConnection conn))
                    continue;
                RpcTaskCompleted(conn, task.Definition.DisplayName, task.AwardedPoints);
                if (conn.FirstObject != null)
                    RpcCelebrate(conn.FirstObject);
            }
        }

        [ObserversRpc]
        private void RpcCelebrate(NetworkObject player)
        {
            if (player != null)
                Celebrated?.Invoke(player.gameObject);
        }

        [TargetRpc]
        private void RpcTaskCompleted(NetworkConnection conn, string taskName, int points)
        {
            LocalTaskCompleted?.Invoke(taskName, points);
        }

        private TaskDefinition CurrentTask()
        {
            if (!string.IsNullOrEmpty(_taskName.Value) && TaskSystem.Instance != null)
            {
                foreach (TaskDefinition def in TaskSystem.Instance.AvailableTasks)
                {
                    if (def != null && def.DisplayName == _taskName.Value)
                        return def;
                }
            }
            return TaskSystem.Instance != null ? TaskSystem.Instance.FindTaskFor(stationType) : null;
        }

        private static void SetPose(Interactor who, PoseType pose)
        {
            if (who == null)
                return;
            PlayerPose p = who.GetComponent<PlayerPose>();
            if (p != null && p.Pose != pose)
                p.ServerSetPose(pose);
        }
    }
}
