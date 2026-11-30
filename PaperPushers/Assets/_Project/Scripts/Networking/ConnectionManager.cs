using System;
using FishNet.Managing;
using FishNet.Transporting;
using FishNet.Transporting.Multipass;
using FishNet.Transporting.Tugboat;
using PaperPushers.Platform;
using UnityEngine;
using SteamTransport = FishySteamworks.FishySteamworks;

namespace PaperPushers.Networking
{
    /// <summary>
    /// The one place that starts/stops networking (ARCHITECTURE.md §3, Network Layer).
    ///
    /// The NetworkManager uses FishNet's <see cref="Multipass"/> transport holding two transports:
    ///  • <see cref="Tugboat"/> — plain UDP, for same-PC / LAN testing.
    ///  • FishySteamworks — Steam relay, for playing with friends over the internet.
    /// We pick which one to use at the moment we host/join, so no inspector switching is needed.
    /// </summary>
    public class ConnectionManager : MonoBehaviour
    {
        public enum ConnectionMode { None, Local, Steam }

        public static ConnectionManager Instance { get; private set; }

        [SerializeField] private NetworkManager networkManager;
        [SerializeField] private Multipass multipass;
        [SerializeField] private Tugboat localTransport;
        [SerializeField] private SteamTransport steamTransport;

        /// <summary>Raised when the local client fully disconnects (for any reason).</summary>
        public event Action ClientStopped;

        public ConnectionMode Mode { get; private set; } = ConnectionMode.None;
        public NetworkManager NetworkManager => networkManager;
        /// <summary>Server is starting or started on any transport.</summary>
        public bool IsServerRunning => AnyTransportActive(server: true);
        /// <summary>Client is starting or started (may still be connecting).</summary>
        public bool IsClientRunning => AnyTransportActive(server: false);
        /// <summary>Client has finished connecting.</summary>
        public bool IsClientConnected => networkManager != null && networkManager.ClientManager.Started;
        public bool IsBusy => IsServerRunning || IsClientRunning;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogError("[Connection] Duplicate ConnectionManager — destroying this one.");
                Destroy(this);
                return;
            }
            Instance = this;

            if (networkManager == null || multipass == null || localTransport == null || steamTransport == null)
                Debug.LogError("[Connection] Missing references. Re-run 'Paper Pushers → Setup → Build Dev Scene'.");
        }

        private void OnEnable()
        {
            if (networkManager != null && networkManager.ClientManager != null)
                networkManager.ClientManager.OnClientConnectionState += OnClientConnectionState;
            // Close Steam sockets before the Steam API shuts down, or FishySteamworks throws on quit.
            SteamBootstrap.BeforeShutdown += Disconnect;
        }

        private void OnDisable()
        {
            if (networkManager != null && networkManager.ClientManager != null)
                networkManager.ClientManager.OnClientConnectionState -= OnClientConnectionState;
            SteamBootstrap.BeforeShutdown -= Disconnect;
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        // ---------- Local (Tugboat) ----------

        public bool HostLocal()
        {
            if (!CanStart())
                return false;
            Mode = ConnectionMode.Local;
            multipass.SetClientTransport(localTransport);
            // Explicit address: an earlier JoinLocal/JoinSteam may have left a remote address on Tugboat.
            bool ok = StartServerOn(localTransport) && networkManager.ClientManager.StartConnection("localhost");
            return FinishStart(ok, "host local game");
        }

        public bool JoinLocal(string address)
        {
            if (!CanStart())
                return false;
            Mode = ConnectionMode.Local;
            multipass.SetClientTransport(localTransport);
            if (string.IsNullOrWhiteSpace(address))
                address = "localhost";
            bool ok = networkManager.ClientManager.StartConnection(address.Trim());
            return FinishStart(ok, $"join {address}");
        }

        // ---------- Steam (FishySteamworks) ----------

        public bool HostSteam()
        {
            if (!CanStart())
                return false;
            Mode = ConnectionMode.Steam;
            multipass.SetClientTransport(steamTransport);
            bool ok = StartServerOn(steamTransport) && networkManager.ClientManager.StartConnection();
            return FinishStart(ok, "host Steam game");
        }

        /// <param name="hostSteamId64">The host's SteamID64 as a string (stored in the Steam lobby data).</param>
        public bool JoinSteam(string hostSteamId64)
        {
            if (!CanStart())
                return false;
            Mode = ConnectionMode.Steam;
            multipass.SetClientTransport(steamTransport);
            bool ok = networkManager.ClientManager.StartConnection(hostSteamId64);
            return FinishStart(ok, $"join Steam host {hostSteamId64}");
        }

        /// <summary>Host (PLAN P6.3): remove a player from the game. They go back to the menu.</summary>
        public bool ServerKick(int clientId)
        {
            if (!IsServerRunning || networkManager.ServerManager.Clients == null || !networkManager.ServerManager.Clients.ContainsKey(clientId))
                return false;
            if (networkManager.ClientManager.Connection != null && networkManager.ClientManager.Connection.ClientId == clientId)
                return false; // not yourself
            Debug.Log($"[Connection] Kicked client {clientId}");
            networkManager.ServerManager.Kick(clientId, FishNet.Managing.Server.KickReason.Unset, FishNet.Managing.Logging.LoggingType.Off);
            return true;
        }

        // ---------- Shared ----------

        public void Disconnect()
        {
            if (networkManager == null || networkManager.ClientManager == null)
                return;
            // Both calls are safe no-ops when already stopped, and also cancel a connection that is
            // still "Starting" (ClientManager/ServerManager.Started are only true once fully started).
            if (IsClientRunning)
                networkManager.ClientManager.StopConnection();
            if (IsServerRunning)
                networkManager.ServerManager.StopConnection(true);
            Mode = ConnectionMode.None;
        }

        private bool CanStart()
        {
            if (networkManager == null)
                return false;
            if (IsBusy)
            {
                Debug.LogWarning("[Connection] Already connected/hosting. Disconnect first.");
                return false;
            }
            return true;
        }

        private bool StartServerOn(Transport transport)
        {
            // Start the server on ONE transport only (Multipass would otherwise start all of them,
            // which logs Steam errors when Steam isn't running).
            int index = IndexOf(transport);
            return index >= 0 && multipass.StartConnection(true, index);
        }

        private bool AnyTransportActive(bool server)
        {
            if (multipass == null)
                return false;
            foreach (Transport t in multipass.Transports)
            {
                if (t != null && t.GetConnectionState(server) != LocalConnectionState.Stopped)
                    return true;
            }
            return false;
        }

        private int IndexOf(Transport transport)
        {
            for (int i = 0; i < multipass.Transports.Count; i++)
            {
                if (multipass.Transports[i] == transport)
                    return i;
            }
            Debug.LogError($"[Connection] {transport.GetType().Name} is not in the Multipass transport list.");
            return -1;
        }

        private bool FinishStart(bool ok, string what)
        {
            if (ok)
            {
                Debug.Log($"[Connection] Starting: {what}.");
                return true;
            }
            Debug.LogError($"[Connection] Failed to {what}. See earlier errors.");
            Disconnect();
            return false;
        }

        private void OnClientConnectionState(ClientConnectionStateArgs args)
        {
            if (args.ConnectionState != LocalConnectionState.Stopped)
                return;

            // If the host's own client stopped, tidy up the server too.
            if (IsServerRunning)
                networkManager.ServerManager.StopConnection(true);
            Mode = ConnectionMode.None;
            ClientStopped?.Invoke();
        }
    }
}
