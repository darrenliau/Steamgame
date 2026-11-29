using System;
using PaperPushers.Platform;
using Steamworks;
using UnityEngine;

namespace PaperPushers.Networking
{
    /// <summary>
    /// Friends-only Steam lobbies (ARCHITECTURE.md §4.1).
    /// The lobby stores the host's SteamID; joiners read it and connect through the Steam relay.
    ///
    /// Join paths supported:
    ///  • Friend accepts an invite / clicks "Join Game" while the game is running → GameLobbyJoinRequested_t
    ///  • Game launched from an invite (Steam passes "+connect_lobby &lt;id&gt;")      → command-line check in Start
    /// </summary>
    public class SteamLobby : MonoBehaviour
    {
        private const string HostAddressKey = "HostAddress";
        private const string GameKey = "game";
        private const string GameValue = "PaperPushers";

        [SerializeField] private int maxPlayers = 10;

        public static SteamLobby Instance { get; private set; }

        public CSteamID CurrentLobby { get; private set; } = CSteamID.Nil;
        public bool InLobby => CurrentLobby != CSteamID.Nil;
        public bool IsLobbyOwner => InLobby && SteamMatchmaking.GetLobbyOwner(CurrentLobby) == SteamBootstrap.LocalSteamId;
        public bool IsAvailable => SteamBootstrap.Initialized && enabled && Instance == this;
        public bool IsCreatingLobby { get; private set; }
        public int MemberCount => InLobby ? SteamMatchmaking.GetNumLobbyMembers(CurrentLobby) : 0;

        // Steamworks.NET callbacks must be kept alive in fields or they're garbage collected.
        private Callback<LobbyCreated_t> _lobbyCreated;
        private Callback<GameLobbyJoinRequested_t> _joinRequested;
        private Callback<LobbyEnter_t> _lobbyEntered;

        private void Awake()
        {
            // SteamBootstrap keeps this GameObject alive across scenes; ignore duplicates.
            if (Instance != null && Instance != this)
            {
                enabled = false;
                return;
            }
            Instance = this;
        }

        private void Start()
        {
            if (Instance != this)
                return;
            if (!SteamBootstrap.Initialized)
            {
                Debug.Log("[SteamLobby] Steam not available — Steam lobbies disabled (local play still works).");
                enabled = false;
                return;
            }

            _lobbyCreated = Callback<LobbyCreated_t>.Create(OnLobbyCreated);
            _joinRequested = Callback<GameLobbyJoinRequested_t>.Create(OnJoinRequested);
            _lobbyEntered = Callback<LobbyEnter_t>.Create(OnLobbyEntered);

            if (ConnectionManager.Instance != null)
                ConnectionManager.Instance.ClientStopped += OnClientStopped;
            SteamBootstrap.BeforeShutdown += LeaveSteamLobbyOnly;

            TryJoinFromCommandLine();
        }

        private void OnDestroy()
        {
            if (Instance != this)
                return;
            if (ConnectionManager.Instance != null)
                ConnectionManager.Instance.ClientStopped -= OnClientStopped;
            SteamBootstrap.BeforeShutdown -= LeaveSteamLobbyOnly;
            LeaveSteamLobbyOnly();
            Instance = null;
        }

        // ---------- Public API ----------

        public void HostLobby()
        {
            if (!IsAvailable || InLobby || IsCreatingLobby)
                return;
            if (ConnectionManager.Instance == null || ConnectionManager.Instance.IsBusy)
            {
                Debug.LogWarning("[SteamLobby] Disconnect before hosting a Steam lobby.");
                return;
            }
            IsCreatingLobby = true;
            SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypeFriendsOnly, maxPlayers);
        }

        public void InviteFriends()
        {
            if (InLobby)
                SteamFriends.ActivateGameOverlayInviteDialog(CurrentLobby);
        }

        /// <summary>Leave the Steam lobby and stop networking.</summary>
        public void Leave()
        {
            LeaveSteamLobbyOnly();
            ConnectionManager.Instance?.Disconnect();
        }

        // ---------- Steam callbacks ----------

        private void OnLobbyCreated(LobbyCreated_t result)
        {
            IsCreatingLobby = false;
            if (result.m_eResult != EResult.k_EResultOK)
            {
                Debug.LogError($"[SteamLobby] Failed to create lobby: {result.m_eResult}");
                return;
            }

            CurrentLobby = new CSteamID(result.m_ulSteamIDLobby);
            SteamMatchmaking.SetLobbyData(CurrentLobby, HostAddressKey, SteamBootstrap.LocalSteamId.ToString());
            SteamMatchmaking.SetLobbyData(CurrentLobby, GameKey, GameValue);
            Debug.Log($"[SteamLobby] Created lobby {CurrentLobby}.");

            if (!ConnectionManager.Instance.HostSteam())
                LeaveSteamLobbyOnly();
        }

        private void OnJoinRequested(GameLobbyJoinRequested_t request)
        {
            JoinLobby(request.m_steamIDLobby);
        }

        // Fires for everyone entering a lobby — including the host right after creating it.
        private void OnLobbyEntered(LobbyEnter_t entered)
        {
            if (entered.m_EChatRoomEnterResponse != (uint)EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess)
            {
                Debug.LogError($"[SteamLobby] Could not enter lobby: {(EChatRoomEnterResponse)entered.m_EChatRoomEnterResponse}");
                return;
            }

            CurrentLobby = new CSteamID(entered.m_ulSteamIDLobby);
            if (IsLobbyOwner)
                return; // the host already started networking in OnLobbyCreated

            string hostAddress = SteamMatchmaking.GetLobbyData(CurrentLobby, HostAddressKey);
            if (string.IsNullOrEmpty(hostAddress))
            {
                Debug.LogError("[SteamLobby] Lobby has no host address — leaving.");
                LeaveSteamLobbyOnly();
                return;
            }

            Debug.Log($"[SteamLobby] Entered lobby {CurrentLobby}; connecting to host {hostAddress}.");
            if (!ConnectionManager.Instance.JoinSteam(hostAddress))
                LeaveSteamLobbyOnly();
        }

        // ---------- Helpers ----------

        private void JoinLobby(CSteamID lobby)
        {
            if (InLobby)
            {
                if (lobby == CurrentLobby)
                    return;
                Leave(); // switching lobbies: drop the current game first
            }
            else if (ConnectionManager.Instance != null && ConnectionManager.Instance.IsBusy)
            {
                ConnectionManager.Instance.Disconnect(); // e.g. was in a local test session
            }

            Debug.Log($"[SteamLobby] Joining lobby {lobby}…");
            SteamMatchmaking.JoinLobby(lobby);
        }

        private void TryJoinFromCommandLine()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "+connect_lobby" && ulong.TryParse(args[i + 1], out ulong id))
                {
                    JoinLobby(new CSteamID(id));
                    return;
                }
            }
        }

        private void OnClientStopped()
        {
            // Lost connection to the host (or the host quit) → leave the Steam lobby too.
            LeaveSteamLobbyOnly();
        }

        private void LeaveSteamLobbyOnly()
        {
            if (!InLobby)
                return;
            if (SteamBootstrap.Initialized)
                SteamMatchmaking.LeaveLobby(CurrentLobby);
            Debug.Log($"[SteamLobby] Left lobby {CurrentLobby}.");
            CurrentLobby = CSteamID.Nil;
        }
    }
}
