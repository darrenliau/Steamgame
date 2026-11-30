using PaperPushers.Platform;
using PaperPushers.Player;
using UnityEngine;

namespace PaperPushers.Networking
{
    /// <summary>
    /// IMGUI debug menu (milestones 1–3). Since P7.2 the real menus (UI/MenuController) do everything a player needs;
    /// this stays as a debug tool: hidden unless you press F1 (or start with -devmenu). Esc frees the mouse to click it.
    /// </summary>
    public class DevMenu : MonoBehaviour
    {
        private const float Width = 300f;

        /// <summary>True while the mouse is over the menu (so a click doesn't re-capture the cursor).</summary>
        public static bool IsPointerOverMenu { get; private set; }

        /// <summary>Shown? (Hidden by default since P7.2 — F1 toggles it.)</summary>
        public bool Visible => _visible;

        [SerializeField] private string localAddress = "localhost";

        // P7.2: the real menus replace this; it's a debug tool now (F1, or start with -devmenu).
        private bool _visible = Diagnostics.LaunchArgs.Has("-devmenu");
        private Rect _area;

        private void Update()
        {
            if (PlayerInputReader.ToggleMenuPressed)
                _visible = !_visible;

            float scale = UiScale();
            Vector2 pointer = PlayerInputReader.MousePosition; // bottom-left origin
            Vector2 mouse = new Vector2(pointer.x, Screen.height - pointer.y) / scale;
            IsPointerOverMenu = _visible && !PlayerController.LocalCursorCaptured && _area.Contains(mouse);
        }

        private void OnGUI()
        {
            if (!_visible)
                return;

            float scale = UiScale();
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));

            ConnectionManager conn = ConnectionManager.Instance;
            SteamLobby lobby = SteamLobby.Instance;

            GUILayout.BeginArea(new Rect(10, 10, Width, Screen.height / scale - 20));
            GUILayout.BeginVertical(GUI.skin.box);

            GUILayout.Label("<b>Paper Pushers — Dev Menu</b> (F1 hides)", RichLabel());

            if (conn == null)
            {
                GUILayout.Label("No ConnectionManager in scene.\nRun Paper Pushers → Setup → Build Dev Scene.");
            }
            else if (!conn.IsBusy && (lobby == null || !lobby.InLobby))
            {
                DrawLocalSection(conn);
                GUILayout.Space(8);
                DrawSteamSection(lobby);
            }
            else
            {
                DrawConnectedSection(conn, lobby);
            }

            if (PlayerController.LocalCursorCaptured)
                GUILayout.Label("<i>Press Esc to use the mouse on this menu.</i>", RichLabel());

            GUILayout.EndVertical();
            if (Event.current.type == EventType.Repaint)
            {
                Rect last = GUILayoutUtility.GetLastRect();
                _area = new Rect(10 + last.x, 10 + last.y, last.width, last.height);
            }
            GUILayout.EndArea();
        }

        private void DrawLocalSection(ConnectionManager conn)
        {
            GUILayout.Label("<b>Local / LAN</b> (Tugboat)", RichLabel());
            if (GUILayout.Button("Host"))
                conn.HostLocal();
            GUILayout.BeginHorizontal();
            localAddress = GUILayout.TextField(localAddress, GUILayout.Width(Width * 0.55f));
            if (GUILayout.Button("Join"))
                conn.JoinLocal(localAddress);
            GUILayout.EndHorizontal();
        }

        private static void DrawSteamSection(SteamLobby lobby)
        {
            GUILayout.Label("<b>Steam</b> (friends over the internet)", RichLabel());
            if (lobby == null || !lobby.IsAvailable)
            {
                GUILayout.Label("Steam not available. Start the Steam client,\ncheck steam_appid.txt, then restart the game.");
                return;
            }

            GUILayout.Label($"Signed in as {SteamBootstrap.LocalPersonaName}");
            GUI.enabled = !lobby.IsCreatingLobby;
            if (GUILayout.Button(lobby.IsCreatingLobby ? "Creating lobby…" : "Host Steam Lobby"))
                lobby.HostLobby();
            GUI.enabled = true;
            GUILayout.Label("To join: accept a friend's invite in Steam\n(or right-click them → Join Game).");
        }

        private static void DrawConnectedSection(ConnectionManager conn, SteamLobby lobby)
        {
            string role = conn.IsServerRunning ? "Hosting" : (conn.IsClientConnected ? "Connected" : "Connecting…");
            GUILayout.Label($"{role} via {conn.Mode}");

            if (conn.IsServerRunning)
                GUILayout.Label($"Players: {conn.NetworkManager.ServerManager.Clients.Count}");

            bool steamLobby = lobby != null && lobby.InLobby;
            if (steamLobby)
            {
                GUILayout.Label($"Steam lobby members: {lobby.MemberCount}");
                if (lobby.IsLobbyOwner && GUILayout.Button("Invite Friends"))
                    lobby.InviteFriends();
                if (Application.isEditor && lobby.IsLobbyOwner)
                    GUILayout.Label("<i>The Steam overlay doesn't work in the editor —\nfriends can right-click you → Join Game.</i>", RichLabel());
            }

            DrawMatchSection(conn);

            if (GUILayout.Button("Leave"))
            {
                if (steamLobby)
                    lobby.Leave();
                else
                    conn.Disconnect();
            }
        }

        /// <summary>P3: start / end shifts (host) and switch team (lobby).</summary>
        private static void DrawMatchSection(ConnectionManager conn)
        {
            Match.MatchController match = Match.MatchController.Instance;
            Match.TeamManager teams = Match.TeamManager.Instance;
            if (match == null || !conn.IsClientConnected)
                return;

            GUILayout.Space(6);
            GUILayout.Label($"<b>Slack Off</b> — {match.Phase}" + (match.Phase == Match.MatchPhase.Shift ? $"  {match.ClockText}" : ""), RichLabel());
            if (conn.IsServerRunning)
            {
                switch (match.Phase)
                {
                    case Match.MatchPhase.Lobby:
                        if (GUILayout.Button("Start Shift"))
                            match.ServerStartShift();
                        break;
                    case Match.MatchPhase.Briefing:
                    case Match.MatchPhase.Shift:
                        if (GUILayout.Button("End Shift Now (17:00)"))
                            match.ServerEndShift();
                        break;
                    case Match.MatchPhase.Results:
                        if (GUILayout.Button("Play Again"))
                            match.ServerBackToLobby();
                        break;
                }
            }
            else if (match.Phase == Match.MatchPhase.Lobby)
            {
                GUILayout.Label("<i>Waiting for the host to start the shift…</i>", RichLabel());
            }

            if (teams != null && match.Phase == Match.MatchPhase.Lobby && GUILayout.Button("Switch Team"))
                teams.RequestSwitch();

            // P6: draw your face; safety.
            if (Appearance.DrawingScreen.Instance != null && GUILayout.Button("Draw your face…"))
                Appearance.DrawingScreen.Instance.Open();
            bool hide = GUILayout.Toggle(Appearance.FaceStorage.HideCustomDrawings, " Hide custom drawings (everyone gets a normal face)");
            if (hide != Appearance.FaceStorage.HideCustomDrawings)
                Appearance.FaceStorage.HideCustomDrawings = hide;
            if (conn.IsServerRunning)
                DrawKickList(conn);

            // P4: the host can make the Boss harmless for practice.
            AI.BossAI boss = AI.BossAI.Instance;
            if (conn.IsServerRunning && boss != null)
            {
                bool catches = GUILayout.Toggle(!boss.Passive, " Boss catches slackers");
                if (catches == boss.Passive)
                    boss.Passive = !catches;
            }

            // P7.3b view settings (moves to the real settings screen in P7.2).
            GUILayout.Space(6);
            bool hands = GUILayout.Toggle(Player.FirstPersonView.ShowHands, " Show hands (first person)");
            if (hands != Player.FirstPersonView.ShowHands)
                Player.FirstPersonView.ShowHands = hands;
            GUILayout.Label($"Field of view: {Player.FirstPersonView.FieldOfView:F0}");
            float fov = GUILayout.HorizontalSlider(Player.FirstPersonView.FieldOfView, 60f, 100f);
            if (Mathf.Abs(fov - Player.FirstPersonView.FieldOfView) > 0.5f)
                Player.FirstPersonView.FieldOfView = fov;
            DrawVoiceSection();
            GUILayout.Label($"Hand bob: {Player.FirstPersonView.BobIntensity:P0}");
            float bob = GUILayout.HorizontalSlider(Player.FirstPersonView.BobIntensity, 0f, 1f);
            if (Mathf.Abs(bob - Player.FirstPersonView.BobIntensity) > 0.01f)
                Player.FirstPersonView.BobIntensity = bob;
        }

        /// <summary>P6.3 host: the player list with a Kick button for everyone but you.</summary>
        private static void DrawKickList(ConnectionManager conn)
        {
            foreach (Player.PlayerIdentity p in Object.FindObjectsByType<Player.PlayerIdentity>())
            {
                if (p.IsOwner)
                    continue;
                string name = string.IsNullOrEmpty(p.DisplayName) ? $"Worker #{p.OwnerId}" : p.DisplayName;
                GUILayout.BeginHorizontal();
                GUILayout.Label(name, GUILayout.Width(Width * 0.6f));
                if (GUILayout.Button("Kick"))
                    conn.ServerKick(p.OwnerId);
                GUILayout.EndHorizontal();
            }
        }

        /// <summary>P5 voice settings (move to the real settings screen in P7.2).</summary>
        private static void DrawVoiceSection()
        {
            Voice.VoiceChat me = Voice.VoiceChat.Local;
            GUILayout.Space(6);
            string state = me != null && me.HasVoice
                ? (Voice.VoiceSettings.OpenMic ? "open mic" : $"hold {Voice.VoiceSettings.PushToTalkKey} to talk")
                : "off — voice chat needs Steam";
            GUILayout.Label($"<b>Voice</b> — {state}", RichLabel());
            GUILayout.Label($"Voice volume: {Voice.VoiceSettings.Volume:P0}");
            float volume = GUILayout.HorizontalSlider(Voice.VoiceSettings.Volume, 0f, 1f);
            if (Mathf.Abs(volume - Voice.VoiceSettings.Volume) > 0.01f)
                Voice.VoiceSettings.Volume = volume;
            bool open = GUILayout.Toggle(Voice.VoiceSettings.OpenMic, " Open mic (no push-to-talk)");
            if (open != Voice.VoiceSettings.OpenMic)
                Voice.VoiceSettings.OpenMic = open;
            if (GUILayout.Button($"Push-to-talk key: {Voice.VoiceSettings.PushToTalkKey}"))
            {
                KeyCode[] keys = Voice.VoiceSettings.PushToTalkKeys;
                int i = System.Array.IndexOf(keys, Voice.VoiceSettings.PushToTalkKey);
                Voice.VoiceSettings.PushToTalkKey = keys[(i + 1) % keys.Length];
            }
            foreach (Voice.VoiceChat v in Object.FindObjectsByType<Voice.VoiceChat>())
            {
                if (v.IsOwner)
                    continue;
                var id = v.GetComponent<Player.PlayerIdentity>();
                string name = id != null && !string.IsNullOrEmpty(id.DisplayName) ? id.DisplayName : $"Worker #{v.OwnerId}";
                bool muted = Voice.VoiceSettings.IsMuted(v.OwnerId);
                bool now = GUILayout.Toggle(muted, $" Mute {name}");
                if (now != muted)
                    Voice.VoiceSettings.SetMuted(v.OwnerId, now);
            }
        }

        private static float UiScale() => Mathf.Clamp(Screen.height / 720f, 1f, 3f);

        private static GUIStyle _rich;
        private static GUIStyle RichLabel()
        {
            if (_rich == null)
                _rich = new GUIStyle(GUI.skin.label) { richText = true, wordWrap = true };
            return _rich;
        }
    }
}
