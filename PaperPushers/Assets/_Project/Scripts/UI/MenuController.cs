using System.Linq;
using System.Text;
using PaperPushers.Appearance;
using PaperPushers.Match;
using PaperPushers.Networking;
using PaperPushers.Player;
using PaperPushers.Voice;
using UnityEngine;
using UnityEngine.UI;

namespace PaperPushers.UI
{
    /// <summary>
    /// The real menus (PLAN P7.2): main menu (Host on Steam, local test host/join, Customise, Settings, Quit), the lobby
    /// panel (players + teams + ready, switch team, invite, host starts, kick/mute), the pause menu (Esc during a shift)
    /// and Settings. Shows the right screen for the connection/match state; calls ConnectionManager / SteamLobby /
    /// match APIs on button presses. Controls are found by name (built by the dev-scene generator).
    /// </summary>
    public class MenuController : MonoBehaviour
    {
        public enum Screen { None, Main, Lobby, Pause }

        [SerializeField] private GameObject mainPanel;
        [SerializeField] private GameObject lobbyPanel;
        [SerializeField] private GameObject pausePanel;
        [SerializeField] private GameObject settingsPanel;

        public const int MaxRows = 10;

        public static MenuController Instance { get; private set; }

        /// <summary>A menu is covering the game: a click shouldn't grab the mouse back.</summary>
        public static bool BlocksGame => Instance != null && (Instance.SettingsOpen || Instance.Current == Screen.Main || Instance.Current == Screen.Pause);

        public Screen Current { get; private set; } = Screen.Main;
        public bool SettingsOpen => settingsPanel != null && settingsPanel.activeSelf;

        private Canvas _canvas;
        private float _nextRefresh;
        private Text _steamStatus, _lobbyTitle, _lobbyHint, _readyLabel, _startLabel;
        private InputField _address;
        private Button _hostSteam, _invite, _start, _playAgain, _endShift, _ready, _switchTeam;
        private readonly Text[] _rowText = new Text[MaxRows];
        private readonly Button[] _rowKick = new Button[MaxRows];
        private readonly Button[] _rowMute = new Button[MaxRows];
        private readonly int[] _rowClient = new int[MaxRows];

        private void Awake()
        {
            Instance = this;
            _canvas = GetComponent<Canvas>();
            WireMain();
            WireLobby();
            WirePause();
            WireSettings();
            if (settingsPanel != null)
                settingsPanel.SetActive(false);
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        // ------------------------------------------------------------------ which screen

        private void Update()
        {
            ConnectionManager cm = ConnectionManager.Instance;
            bool connected = cm != null && cm.IsClientConnected && VoiceChat.Local != null;
            MatchController match = MatchController.Instance;
            MatchPhase phase = match != null && connected ? match.Phase : MatchPhase.Lobby;

            Screen screen;
            if (!connected)
                screen = Screen.Main;
            else if (phase == MatchPhase.Lobby || phase == MatchPhase.Results)
                screen = Screen.Lobby;
            else if (!PlayerController.LocalCursorCaptured && !DrawingScreen.IsOpen)
                screen = Screen.Pause;
            else
                screen = Screen.None;
            Current = screen;

            SetActive(mainPanel, screen == Screen.Main && !SettingsOpen && !DrawingScreen.IsOpen);
            SetActive(lobbyPanel, screen == Screen.Lobby && !SettingsOpen && !DrawingScreen.IsOpen);
            SetActive(pausePanel, screen == Screen.Pause && !SettingsOpen);

            // Draw through the active camera (like the HUD) so screenshots and recordings include the menus.
            Camera cam = FirstPersonView.ActiveOverlay != null ? FirstPersonView.ActiveOverlay : Camera.main;
            if (_canvas != null && cam != null && _canvas.worldCamera != cam)
            {
                _canvas.renderMode = RenderMode.ScreenSpaceCamera;
                _canvas.worldCamera = cam;
                _canvas.planeDistance = Mathf.Max(cam.nearClipPlane * 2f, 0.1f);
            }

            if (Time.unscaledTime >= _nextRefresh)
            {
                _nextRefresh = Time.unscaledTime + 0.2f;
                RefreshMain(cm);
                if (screen == Screen.Lobby)
                    RefreshLobby(match, phase);
                if (_endShift != null)
                    _endShift.gameObject.SetActive(cm != null && cm.IsServerRunning);
            }
        }

        private static void SetActive(GameObject go, bool active)
        {
            if (go != null && go.activeSelf != active)
                go.SetActive(active);
        }

        // ------------------------------------------------------------------ main menu

        private void WireMain()
        {
            _hostSteam = Find<Button>(mainPanel, "Button_HostSteam");
            _steamStatus = Find<Text>(mainPanel, "Text_SteamStatus");
            _address = Find<InputField>(mainPanel, "Input_Address");
            On(mainPanel, "Button_HostSteam", () => SteamLobby.Instance?.HostLobby());
            On(mainPanel, "Button_HostLocal", HostLocal);
            On(mainPanel, "Button_JoinLocal", () => ConnectionManager.Instance?.JoinLocal(_address != null && !string.IsNullOrWhiteSpace(_address.text) ? _address.text.Trim() : "localhost"));
            On(mainPanel, "Button_Customise", OpenCustomise);
            On(mainPanel, "Button_Settings", OpenSettings);
            On(mainPanel, "Button_Quit", Quit);
        }

        /// <summary>Main menu → Local test → Host. Public for tests.</summary>
        public void HostLocal() => ConnectionManager.Instance?.HostLocal();

        private void RefreshMain(ConnectionManager cm)
        {
            SteamLobby lobby = SteamLobby.Instance;
            bool steam = lobby != null && lobby.IsAvailable;
            if (_hostSteam != null)
                _hostSteam.interactable = steam && !lobby.IsCreatingLobby && (cm == null || !cm.IsBusy);
            if (_steamStatus != null)
            {
                _steamStatus.text = cm != null && cm.IsBusy && !cm.IsClientConnected ? "Connecting…"
                    : steam ? $"Signed in to Steam as {Platform.SteamBootstrap.LocalPersonaName}. Friends join by accepting your invite (or right-click you → Join Game)."
                    : "Steam isn't running — start Steam and restart the game to play online. Local test still works.";
            }
        }

        // ------------------------------------------------------------------ lobby

        private void WireLobby()
        {
            _lobbyTitle = Find<Text>(lobbyPanel, "Text_LobbyTitle");
            _lobbyHint = Find<Text>(lobbyPanel, "Text_Hint");
            _ready = Find<Button>(lobbyPanel, "Button_Ready");
            _readyLabel = _ready != null ? _ready.GetComponentInChildren<Text>() : null;
            _switchTeam = Find<Button>(lobbyPanel, "Button_SwitchTeam");
            _invite = Find<Button>(lobbyPanel, "Button_Invite");
            _start = Find<Button>(lobbyPanel, "Button_Start");
            _startLabel = _start != null ? _start.GetComponentInChildren<Text>() : null;
            _playAgain = Find<Button>(lobbyPanel, "Button_PlayAgain");
            On(lobbyPanel, "Button_Ready", ToggleReady);
            On(lobbyPanel, "Button_SwitchTeam", () => TeamManager.Instance?.RequestSwitch());
            On(lobbyPanel, "Button_Invite", () => SteamLobby.Instance?.InviteFriends());
            On(lobbyPanel, "Button_Start", StartShift);
            On(lobbyPanel, "Button_PlayAgain", () => MatchController.Instance?.ServerBackToLobby());
            On(lobbyPanel, "Button_Customise", OpenCustomise);
            On(lobbyPanel, "Button_Settings", OpenSettings);
            On(lobbyPanel, "Button_Leave", Leave);
            for (int i = 0; i < MaxRows; i++)
            {
                int row = i;
                _rowText[i] = Find<Text>(lobbyPanel, $"Row_{i}");
                _rowKick[i] = Find<Button>(lobbyPanel, $"Kick_{i}");
                _rowMute[i] = Find<Button>(lobbyPanel, $"Mute_{i}");
                _rowKick[i]?.onClick.AddListener(() => ConnectionManager.Instance?.ServerKick(_rowClient[row]));
                _rowMute[i]?.onClick.AddListener(() => VoiceSettings.SetMuted(_rowClient[row], !VoiceSettings.IsMuted(_rowClient[row])));
            }
        }

        public void ToggleReady()
        {
            int me = MyId();
            if (LobbyReady.Instance != null && me >= 0)
                LobbyReady.Instance.SetReady(!LobbyReady.Instance.IsReady(me));
        }

        public void StartShift() => MatchController.Instance?.ServerStartShift();

        private void RefreshLobby(MatchController match, MatchPhase phase)
        {
            ConnectionManager cm = ConnectionManager.Instance;
            SteamLobby steam = SteamLobby.Instance;
            bool host = cm != null && cm.IsServerRunning;
            bool inSteamLobby = steam != null && steam.InLobby;
            TeamManager teams = TeamManager.Instance;
            LobbyReady ready = LobbyReady.Instance;
            int me = MyId();

            var players = FindObjectsByType<PlayerIdentity>().Where(p => p.IsSpawned).OrderBy(p => p.OwnerId).ToList();
            int readyCount = players.Count(p => ready != null && ready.IsReady(p.OwnerId));
            if (_lobbyTitle != null)
                _lobbyTitle.text = phase == MatchPhase.Results
                    ? "SHIFT OVER"
                    : $"LOBBY — {(inSteamLobby ? "Steam" : "local game")} · {players.Count} player{(players.Count == 1 ? "" : "s")} · {readyCount} ready";

            for (int i = 0; i < MaxRows; i++)
            {
                bool used = i < players.Count;
                if (_rowText[i] != null)
                    _rowText[i].gameObject.SetActive(used);
                if (!used)
                {
                    _rowKick[i]?.gameObject.SetActive(false);
                    _rowMute[i]?.gameObject.SetActive(false);
                    continue;
                }
                PlayerIdentity p = players[i];
                _rowClient[i] = p.OwnerId;
                TeamId team = teams != null ? teams.TeamOf(p.OwnerId) : TeamId.None;
                string name = string.IsNullOrEmpty(p.DisplayName) ? $"Worker #{p.OwnerId}" : p.DisplayName;
                var sb = new StringBuilder();
                sb.Append(ready != null && ready.IsReady(p.OwnerId) ? "<color=#7CE07C>✔</color> " : "<color=#888888>·</color> ");
                sb.Append(name);
                if (p.OwnerId == me) sb.Append(" (you)");
                if (p.OwnerId == 0) sb.Append(" (host)");
                sb.Append($"  <color=#{ColorUtility.ToHtmlStringRGB(TeamManager.ColourOf(team))}>{TeamManager.NameOf(team)}</color>");
                if (_rowText[i] != null)
                    _rowText[i].text = sb.ToString();
                bool other = p.OwnerId != me;
                _rowKick[i]?.gameObject.SetActive(host && other);
                if (_rowMute[i] != null)
                {
                    _rowMute[i].gameObject.SetActive(other);
                    Text t = _rowMute[i].GetComponentInChildren<Text>();
                    if (t != null)
                        t.text = VoiceSettings.IsMuted(p.OwnerId) ? "Unmute" : "Mute";
                }
            }

            bool lobbyPhase = phase == MatchPhase.Lobby;
            bool iAmReady = ready != null && ready.IsReady(me);
            _ready?.gameObject.SetActive(lobbyPhase);
            if (_readyLabel != null)
                _readyLabel.text = iAmReady ? "Ready ✔ (click to un-ready)" : "I'm ready";
            _switchTeam?.gameObject.SetActive(lobbyPhase);
            _invite?.gameObject.SetActive(inSteamLobby && steam.IsLobbyOwner);
            _start?.gameObject.SetActive(host && lobbyPhase);
            if (_startLabel != null)
                _startLabel.text = readyCount == players.Count ? "Start the shift" : $"Start anyway ({readyCount}/{players.Count} ready)";
            _playAgain?.gameObject.SetActive(host && phase == MatchPhase.Results);
            if (_lobbyHint != null)
                _lobbyHint.text = PlayerController.LocalCursorCaptured
                    ? "Press Esc to use the mouse on this panel"
                    : (host ? "Click the office to walk around again" : "Waiting for the host to start the shift…");
        }

        // ------------------------------------------------------------------ pause

        private void WirePause()
        {
            _endShift = Find<Button>(pausePanel, "Button_EndShift");
            On(pausePanel, "Button_Resume", Resume);
            On(pausePanel, "Button_Settings", OpenSettings);
            On(pausePanel, "Button_EndShift", () => MatchController.Instance?.ServerEndShift());
            On(pausePanel, "Button_Leave", Leave);
            On(pausePanel, "Button_Quit", Quit);
        }

        public void Resume() => PlayerController.CaptureCursor();

        /// <summary>Leave the game (or the Steam lobby) and go back to the main menu.</summary>
        public void Leave()
        {
            SteamLobby lobby = SteamLobby.Instance;
            if (lobby != null && lobby.InLobby)
                lobby.Leave();
            else
                ConnectionManager.Instance?.Disconnect();
        }

        private static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private static void OpenCustomise() => DrawingScreen.Instance?.Open();

        // ------------------------------------------------------------------ settings

        private Slider _sensitivity, _fov, _master, _voice, _bob;
        private Toggle _hands, _openMic, _hideDrawings;
        private Text _pttLabel;

        private void WireSettings()
        {
            _sensitivity = Find<Slider>(settingsPanel, "Slider_Sensitivity");
            _fov = Find<Slider>(settingsPanel, "Slider_Fov");
            _master = Find<Slider>(settingsPanel, "Slider_Master");
            _voice = Find<Slider>(settingsPanel, "Slider_Voice");
            _bob = Find<Slider>(settingsPanel, "Slider_Bob");
            _hands = Find<Toggle>(settingsPanel, "Toggle_Hands");
            _openMic = Find<Toggle>(settingsPanel, "Toggle_OpenMic");
            _hideDrawings = Find<Toggle>(settingsPanel, "Toggle_HideDrawings");
            Button ptt = Find<Button>(settingsPanel, "Button_PttKey");
            _pttLabel = ptt != null ? ptt.GetComponentInChildren<Text>() : null;

            Range(_sensitivity, GameSettings.MinSensitivity, GameSettings.MaxSensitivity, v => GameSettings.MouseSensitivity = v);
            Range(_fov, 60f, 100f, v => FirstPersonView.FieldOfView = v);
            Range(_master, 0f, 1f, v => GameSettings.MasterVolume = v);
            Range(_voice, 0f, 1f, v => VoiceSettings.Volume = v);
            Range(_bob, 0f, 1f, v => FirstPersonView.BobIntensity = v);
            _hands?.onValueChanged.AddListener(v => { FirstPersonView.ShowHands = v; RefreshSettingLabels(); });
            _openMic?.onValueChanged.AddListener(v => { VoiceSettings.OpenMic = v; RefreshSettingLabels(); });
            _hideDrawings?.onValueChanged.AddListener(v => { FaceStorage.HideCustomDrawings = v; RefreshSettingLabels(); });
            ptt?.onClick.AddListener(() =>
            {
                KeyCode[] keys = VoiceSettings.PushToTalkKeys;
                VoiceSettings.PushToTalkKey = keys[(System.Array.IndexOf(keys, VoiceSettings.PushToTalkKey) + 1) % keys.Length];
                RefreshSettingLabels();
            });
            On(settingsPanel, "Button_Back", CloseSettings);
        }

        private void Range(Slider s, float min, float max, System.Action<float> set)
        {
            if (s == null)
                return;
            s.minValue = min;
            s.maxValue = max;
            s.onValueChanged.AddListener(v => { set(v); RefreshSettingLabels(); });
        }

        public void OpenSettings()
        {
            if (settingsPanel == null)
                return;
            _sensitivity?.SetValueWithoutNotify(GameSettings.SavedMouseSensitivity);
            _fov?.SetValueWithoutNotify(FirstPersonView.FieldOfView);
            _master?.SetValueWithoutNotify(GameSettings.MasterVolume);
            _voice?.SetValueWithoutNotify(VoiceSettings.Volume);
            _bob?.SetValueWithoutNotify(FirstPersonView.BobIntensity);
            _hands?.SetIsOnWithoutNotify(FirstPersonView.ShowHands);
            _openMic?.SetIsOnWithoutNotify(VoiceSettings.OpenMic);
            _hideDrawings?.SetIsOnWithoutNotify(FaceStorage.HideCustomDrawings);
            settingsPanel.SetActive(true);
            PlayerController.ReleaseCursor();
            RefreshSettingLabels();
        }

        public void CloseSettings() => settingsPanel?.SetActive(false);

        private void RefreshSettingLabels()
        {
            SetLabel("Label_Sensitivity", $"Mouse sensitivity: {GameSettings.SavedMouseSensitivity:F2}");
            SetLabel("Label_Fov", $"Field of view: {FirstPersonView.FieldOfView:F0}°");
            SetLabel("Label_Master", $"Master volume: {GameSettings.MasterVolume:P0}");
            SetLabel("Label_Voice", $"Voice volume: {VoiceSettings.Volume:P0}");
            SetLabel("Label_Bob", $"Hand bob: {FirstPersonView.BobIntensity:P0} (0 = reduce motion)");
            if (_pttLabel != null)
                _pttLabel.text = $"Push-to-talk key: {VoiceSettings.PushToTalkKey}";
        }

        private void SetLabel(string name, string text)
        {
            Text t = Find<Text>(settingsPanel, name);
            if (t != null)
                t.text = text;
        }

        // ------------------------------------------------------------------ helpers

        private static int MyId()
        {
            var cm = FishNet.InstanceFinder.ClientManager;
            return cm != null && cm.Connection != null && cm.Connection.IsValid ? cm.Connection.ClientId : -1;
        }

        private static T Find<T>(GameObject root, string name) where T : Component
        {
            if (root == null)
                return null;
            foreach (T c in root.GetComponentsInChildren<T>(true))
            {
                if (c.name == name)
                    return c;
            }
            return null;
        }

        private static void On(GameObject root, string name, UnityEngine.Events.UnityAction action) =>
            Find<Button>(root, name)?.onClick.AddListener(action);
    }
}
