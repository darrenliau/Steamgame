using System;
using System.Collections.Generic;
using System.Linq;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using FishNet.Transporting;

namespace PaperPushers.Match
{
    /// <summary>
    /// Ready-up in the lobby (PLAN P7.2): each player marks themselves ready; the host sees who is and can start
    /// (or start anyway). Cleared when a shift starts and when a player leaves. Lives on the Match object.
    /// </summary>
    public class LobbyReady : NetworkBehaviour
    {
        private readonly SyncDictionary<int, bool> _ready = new SyncDictionary<int, bool>();

        public static LobbyReady Instance { get; private set; }
        public event Action Changed;

        private void Awake()
        {
            Instance = this;
            _ready.OnChange += (_, __, ___, ____) => Changed?.Invoke();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        public bool IsReady(int clientId) => _ready.TryGetValue(clientId, out bool r) && r;

        /// <summary>Everyone in this list is ready (and there's at least one).</summary>
        public bool AllReady(IEnumerable<int> clientIds)
        {
            List<int> ids = clientIds.ToList();
            return ids.Count > 0 && ids.All(IsReady);
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            NetworkManager.ServerManager.OnRemoteConnectionState += OnRemoteConnectionState;
            if (MatchController.Instance != null)
                MatchController.Instance.PhaseChanged += OnPhaseChanged;
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            if (NetworkManager != null)
                NetworkManager.ServerManager.OnRemoteConnectionState -= OnRemoteConnectionState;
            if (MatchController.Instance != null)
                MatchController.Instance.PhaseChanged -= OnPhaseChanged;
        }

        private void OnPhaseChanged(MatchPhase phase)
        {
            if (phase == MatchPhase.Briefing)
                _ready.Clear();
        }

        private void OnRemoteConnectionState(NetworkConnection conn, RemoteConnectionStateArgs args)
        {
            if (args.ConnectionState == RemoteConnectionState.Stopped)
                _ready.Remove(conn.ClientId);
        }

        /// <summary>Client: I'm ready / not ready.</summary>
        public void SetReady(bool ready) => RpcSetReady(ready);

        [ServerRpc(RequireOwnership = false)]
        private void RpcSetReady(bool ready, NetworkConnection sender = null)
        {
            if (sender == null || MatchController.Instance == null || MatchController.Instance.Phase != MatchPhase.Lobby)
                return;
            _ready[sender.ClientId] = ready;
        }
    }
}
