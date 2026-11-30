using System;
using System.Collections.Generic;
using System.Linq;
using FishNet.Connection;
using FishNet.Object;
using UnityEngine;

namespace PaperPushers.Match
{
    /// <summary>
    /// Per-team Slacker Lists (PLAN P3.4). The host deals and updates them; each player is sent only their own
    /// team's list (TargetRpc), plus the contested tasks both teams can see. Clients keep the local copy in
    /// <see cref="LocalTasks"/> / <see cref="LocalContested"/>.
    /// </summary>
    public class SlackerLists : NetworkBehaviour
    {
        public static SlackerLists Instance { get; private set; }

        /// <summary>This client's team's private Slacker List (task ids).</summary>
        public static IReadOnlyList<string> LocalTasks => _localTasks;
        /// <summary>Contested task ids (both teams).</summary>
        public static IReadOnlyList<string> LocalContested => _localContested;
        /// <summary>True while lists are in force (Briefing/Shift) on this client.</summary>
        public static bool LocalActive { get; private set; }
        /// <summary>Raised on this client when its list changes.</summary>
        public static event Action LocalChanged;

        private static readonly List<string> _localTasks = new List<string>();
        private static readonly List<string> _localContested = new List<string>();

        // Host state.
        private SlackerListRules.Lists _lists;
        private List<string> _pool = new List<string>();
        private System.Random _rng = new System.Random(1);
        public bool ServerActive => _lists != null;

        public static bool LocalAllows(string taskId) => !LocalActive || _localTasks.Contains(taskId) || _localContested.Contains(taskId);

        private void Awake() => Instance = this;

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
            ClearLocal();
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
            ClearLocal();
        }

        private static void ClearLocal()
        {
            _localTasks.Clear();
            _localContested.Clear();
            LocalActive = false;
            LocalChanged?.Invoke();
        }

        // ------------------------------------------------------------------ host

        public bool ServerAllows(TeamId team, string taskId) => _lists == null || _lists.Allows(team, taskId);

        public IReadOnlyList<string> ServerListFor(TeamId team) => _lists?.For(team) ?? new List<string>();
        public IReadOnlyList<string> ServerContested => _lists?.Contested ?? new List<string>();

        public void ServerDeal(IEnumerable<string> pool, int size, int contested, int seed, IReadOnlyCollection<string> alwaysContested = null)
        {
            _pool = pool.Distinct().ToList();
            _rng = new System.Random(seed);
            _lists = SlackerListRules.Deal(_pool, size, contested, _rng, alwaysContested);
            Debug.Log($"[Lists] Dealt: Accounts [{string.Join(",", _lists.Accounts)}] Marketing [{string.Join(",", _lists.Marketing)}] contested [{string.Join(",", _lists.Contested)}]");
            ServerSendAll();
        }

        public void ServerComplete(TeamId team, string taskId)
        {
            if (_lists == null)
                return;
            SlackerListRules.Complete(_lists, team, taskId, _pool, _rng);
            ServerSendAll();
        }

        public void ServerStop()
        {
            _lists = null;
            RpcClear();
        }

        /// <summary>Send a single player their team's list (e.g. a late joiner).</summary>
        public void ServerSendTo(int clientId, TeamId team)
        {
            if (_lists == null || !ServerManager.Clients.TryGetValue(clientId, out NetworkConnection conn))
                return;
            RpcSetList(conn, (int)team, _lists.For(team).ToArray(), _lists.Contested.ToArray());
        }

        private void ServerSendAll()
        {
            TeamManager teams = TeamManager.Instance;
            if (teams == null)
                return;
            foreach (int clientId in teams.Players.ToList())
                ServerSendTo(clientId, teams.TeamOf(clientId));
        }

        [TargetRpc]
        private void RpcSetList(NetworkConnection conn, int team, string[] tasks, string[] contested)
        {
            _localTasks.Clear();
            _localTasks.AddRange(tasks);
            _localContested.Clear();
            _localContested.AddRange(contested);
            LocalActive = true;
            Debug.Log($"[Lists] My team ({TeamManager.NameOf((TeamId)team)}) list: [{string.Join(",", tasks)}] contested [{string.Join(",", contested)}]");
            LocalChanged?.Invoke();
        }

        [ObserversRpc]
        private void RpcClear() => ClearLocal();
    }
}
