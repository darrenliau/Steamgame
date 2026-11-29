using System;
using Steamworks;
using UnityEngine;

namespace PaperPushers.Platform
{
    /// <summary>
    /// Initialises the Steam API once per app run and pumps its callbacks every frame.
    /// Runs before other scripts so they can check <see cref="Initialized"/>.
    ///
    /// If Steam isn't running (or steam_appid.txt is missing) the game still works with
    /// local networking — only the Steam features are disabled.
    /// </summary>
    [DefaultExecutionOrder(-1000)]
    public class SteamBootstrap : MonoBehaviour
    {
        public static bool Initialized { get; private set; }
        public static string LocalPersonaName { get; private set; } = string.Empty;
        public static CSteamID LocalSteamId { get; private set; } = CSteamID.Nil;

        /// <summary>
        /// Raised just before SteamAPI.Shutdown. Anything holding Steam sockets or lobbies
        /// (ConnectionManager, SteamLobby) must release them here — Unity calls OnApplicationQuit
        /// on every object before any OnDestroy, so waiting for OnDestroy is too late.
        /// </summary>
        public static event Action BeforeShutdown;

        private static SteamBootstrap _instance;

        private void Awake()
        {
            if (_instance != null)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            DontDestroyOnLoad(gameObject);

            if (!Packsize.Test())
                Debug.LogError("[Steam] Packsize test failed: wrong Steamworks.NET build for this platform.");
            if (!DllCheck.Test())
                Debug.LogError("[Steam] DllCheck test failed: steam_api library version mismatch.");

            try
            {
                Initialized = SteamAPI.Init();
            }
            catch (DllNotFoundException e)
            {
                Debug.LogError($"[Steam] steam_api native library not found: {e.Message}");
                Initialized = false;
            }

            if (!Initialized)
            {
                Debug.LogWarning("[Steam] SteamAPI.Init failed — Steam features disabled. " +
                                 "Is the Steam client running and logged in? Is steam_appid.txt next to the project/exe?");
                return;
            }

            LocalPersonaName = SteamFriends.GetPersonaName();
            LocalSteamId = SteamUser.GetSteamID();
            Debug.Log($"[Steam] Initialised. Logged in as {LocalPersonaName}.");
        }

        private void Update()
        {
            if (Initialized)
                SteamAPI.RunCallbacks();
        }

        private void OnApplicationQuit()
        {
            Shutdown();
        }

        private void OnDestroy()
        {
            if (_instance == this)
                Shutdown();
        }

        private static void Shutdown()
        {
            if (!Initialized)
                return;
            try
            {
                BeforeShutdown?.Invoke();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
            }
            SteamAPI.Shutdown();
            Initialized = false;
        }
    }
}
