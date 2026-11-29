using System;
using System.Linq;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using FishNet.Transporting;
using UnityEngine;

namespace PaperPushers.Match
{
    /// <summary>
    /// Two teams (PLAN P3.2): newcomers join the smaller team (late joiners too), players can switch in the
    /// lobby if teams stay within one of each other. Team membership is synced to everyone.
    /// </summary>
    public class TeamManager : NetworkBehaviour
    {
        public static readonly Color AccountsColour = new Color(0.30f, 0.55f, 0.95f);
        public static readonly Color MarketingColour = new Color(0.98f, 0.55f, 0.20f);

        private readonly SyncDictionary<int, TeamId> _teams = new SyncDictionary<int, TeamId>();

        public static TeamManager Instance { get; private set; }

        /// <summary>Raised on every client (and host) when anyone's team changes.</summary>
        public event Action TeamsChanged;
        /// <summary>Host: a player was given a team (for sending them their Slacker List).</summary>
        public event Action<int, TeamId> ServerPlayerAssigned;

        public static Color ColourOf(TeamId t) => t == TeamId.Accounts ? AccountsColour : t == TeamId.Marketing ? MarketingColour : Color.white;
        public static string NameOf(TeamId t) => t == TeamId.Accounts ? "Accounts" : t == TeamId.Marketing ? "Marketing" : "No team";

        private void Awake()
        {
            Instance = this;
            _teams.OnChange += (_, __, ___, ____) => TeamsChanged?.Invoke();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        public TeamId TeamOf(int clientId) => _teams.TryGetValue(clientId, out TeamId t) ? t : TeamId.None;
        public int Count(TeamId t) => _teams.Values.Count(v => v == t);
        public int[] Members(TeamId t) => _teams.Where(kv => kv.Value == t).Select(kv => kv.Key).ToArray();
        public System.Collections.Generic.IEnumerable<int> Players => _teams.Keys;

        public override void OnStartServer()
        {
            base.OnStartServer();
            ServerManager.OnRemoteConnectionState += OnRemoteConnectionState;
            foreach (NetworkConnection c in ServerManager.Clients.Values)
                ServerAssign(c.ClientId);
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            ServerManager.OnRemoteConnectionState -= OnRemoteConnectionState;
            _teams.Clear();
        }

        private void OnRemoteConnectionState(NetworkConnection conn, RemoteConnectionStateArgs args)
        {
            if (args.ConnectionState == RemoteConnectionState.Started)
                ServerAssign(conn.ClientId);
            else if (args.ConnectionState == RemoteConnectionState.Stopped && _teams.Remove(conn.ClientId))
                Debug.Log($"[Teams] Client {conn.ClientId} left");
        }

        /// <summary>Host: give a player a team if they don't have one (the smaller team).</summary>
        public TeamId ServerAssign(int clientId)
        {
            if (_teams.TryGetValue(clientId, out TeamId existing))
                return existing;
            TeamId team = TeamRules.TeamForNewPlayer(Count(TeamId.Accounts), Count(TeamId.Marketing));
            _teams[clientId] = team;
            Debug.Log($"[Teams] Client {clientId} → {NameOf(team)} ({Count(TeamId.Accounts)} v {Count(TeamId.Marketing)})");
            ServerPlayerAssigned?.Invoke(clientId, team);
            return team;
        }

        /// <summary>Host: put a player on a team directly (tests, ownerless bots).</summary>
        public void ServerSet(int clientId, TeamId team)
        {
            _teams[clientId] = team;
            ServerPlayerAssigned?.Invoke(clientId, team);
        }

        /// <summary>Host: re-split evenly if teams drifted (people left) — only between matches.</summary>
        public void ServerRebalanceIfNeeded()
        {
            if (Math.Abs(Count(TeamId.Accounts) - Count(TeamId.Marketing)) <= 1)
                return;
            foreach (var kv in TeamRules.Balance(_teams.Keys.OrderBy(k => k).ToList()))
            {
                _teams[kv.Key] = kv.Value;
                ServerPlayerAssigned?.Invoke(kv.Key, kv.Value);
            }
            Debug.Log($"[Teams] Rebalanced: {Count(TeamId.Accounts)} v {Count(TeamId.Marketing)}");
        }

        /// <summary>Lobby only: ask to change team.</summary>
        public void RequestSwitch() => RpcRequestSwitch();

        [ServerRpc(RequireOwnership = false)]
        private void RpcRequestSwitch(NetworkConnection caller = null)
        {
            if (caller == null || MatchController.Instance == null || MatchController.Instance.Phase != MatchPhase.Lobby)
                return;
            TeamId from = TeamOf(caller.ClientId);
            if (!TeamRules.CanSwitch(from, Count(TeamId.Accounts), Count(TeamId.Marketing)))
            {
                Debug.Log($"[Teams] Client {caller.ClientId} can't switch (teams would be uneven)");
                return;
            }
            ServerSet(caller.ClientId, TeamRules.Other(from));
            Debug.Log($"[Teams] Client {caller.ClientId} switched to {NameOf(TeamRules.Other(from))}");
        }
    }
}
