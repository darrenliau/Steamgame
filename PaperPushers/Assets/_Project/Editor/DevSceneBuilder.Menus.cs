using PaperPushers.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace PaperPushers.EditorTools
{
    /// <summary>
    /// P7.2 real menus: main menu, lobby panel, pause menu and settings on one canvas, driven by
    /// <see cref="MenuController"/> (controls are found by name, so keep the names in sync).
    /// </summary>
    public static partial class DevSceneBuilder
    {
        private static DefaultControls.Resources _uiResources;

        private static void BuildMenus()
        {
            _uiResources = new DefaultControls.Resources
            {
                standard = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd"),
                background = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd"),
                inputField = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/InputFieldBackground.psd"),
                knob = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd"),
                checkmark = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Checkmark.psd"),
            };

            var root = new GameObject("Menus", typeof(RectTransform));
            Canvas canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; // MenuController switches to the active camera
            canvas.sortingOrder = 40;
            var scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = 0.5f;
            root.AddComponent<GraphicRaycaster>();

            Color panelColour = new Color(0.07f, 0.08f, 0.11f, 0.88f);
            Color go = new Color(0.2f, 0.5f, 0.25f), neutral = new Color(0.25f, 0.28f, 0.35f), danger = new Color(0.45f, 0.2f, 0.2f);

            // ---- Main menu
            GameObject main = Panel(root.transform, "MainPanel", Vector2.zero, Vector2.zero, panelColour, fullScreen: true);
            Label(main.transform, "Title", new Vector2(0f, 235f), new Vector2(900f, 80f), 64, "PAPER PUSHERS", new Color(1f, 0.92f, 0.5f));
            Label(main.transform, "Subtitle", new Vector2(0f, 180f), new Vector2(900f, 34f), 24, "Slack off with your team. Don't get caught by the Boss.", Color.white);
            UiButton("Button_HostSteam", main.transform, new Vector2(0f, 110f), new Vector2(360f, 50f), "Host a game on Steam", go);
            Label(main.transform, "Text_SteamStatus", new Vector2(0f, 62f), new Vector2(900f, 40f), 17, "", new Color(0.8f, 0.85f, 0.95f));
            Label(main.transform, "LocalHeading", new Vector2(0f, 18f), new Vector2(600f, 28f), 18, "Local test (same PC / LAN)", new Color(0.7f, 0.75f, 0.85f));
            UiButton("Button_HostLocal", main.transform, new Vector2(0f, -22f), new Vector2(360f, 44f), "Host local test", neutral);
            InputField address = Input(main.transform, "Input_Address", new Vector2(-70f, -76f), new Vector2(220f, 40f), "localhost");
            address.text = "localhost";
            UiButton("Button_JoinLocal", main.transform, new Vector2(115f, -76f), new Vector2(130f, 40f), "Join", neutral);
            UiButton("Button_Customise", main.transform, new Vector2(0f, -140f), new Vector2(360f, 44f), "Customise — draw your face", neutral);
            UiButton("Button_Settings", main.transform, new Vector2(0f, -192f), new Vector2(360f, 44f), "Settings", neutral);
            UiButton("Button_Quit", main.transform, new Vector2(0f, -244f), new Vector2(360f, 44f), "Quit", danger);

            // ---- Lobby (left side, the office stays visible)
            GameObject lobby = Panel(root.transform, "LobbyPanel", new Vector2(-440f, 0f), new Vector2(390f, 690f), panelColour);
            Label(lobby.transform, "Text_LobbyTitle", new Vector2(0f, 315f), new Vector2(370f, 40f), 20, "LOBBY", new Color(1f, 0.92f, 0.5f));
            for (int i = 0; i < MenuController.MaxRows; i++)
            {
                float y = 270f - i * 32f;
                Text row = Label(lobby.transform, $"Row_{i}", new Vector2(-62f, y), new Vector2(250f, 30f), 17, "", Color.white);
                row.alignment = TextAnchor.MiddleLeft;
                UiButton($"Mute_{i}", lobby.transform, new Vector2(100f, y), new Vector2(64f, 26f), "Mute", neutral);
                UiButton($"Kick_{i}", lobby.transform, new Vector2(160f, y), new Vector2(46f, 26f), "Kick", danger);
            }
            UiButton("Button_Ready", lobby.transform, new Vector2(0f, -60f), new Vector2(350f, 38f), "I'm ready", go);
            UiButton("Button_SwitchTeam", lobby.transform, new Vector2(0f, -102f), new Vector2(350f, 36f), "Switch team", neutral);
            UiButton("Button_Invite", lobby.transform, new Vector2(0f, -142f), new Vector2(350f, 36f), "Invite Steam friends", neutral);
            UiButton("Button_Start", lobby.transform, new Vector2(0f, -184f), new Vector2(350f, 40f), "Start the shift", go);
            UiButton("Button_PlayAgain", lobby.transform, new Vector2(0f, -184f), new Vector2(350f, 40f), "Back to the lobby (play again)", go);
            UiButton("Button_Customise", lobby.transform, new Vector2(-88f, -228f), new Vector2(170f, 36f), "Customise", neutral);
            UiButton("Button_Settings", lobby.transform, new Vector2(88f, -228f), new Vector2(170f, 36f), "Settings", neutral);
            UiButton("Button_Leave", lobby.transform, new Vector2(0f, -270f), new Vector2(350f, 36f), "Leave", danger);
            Label(lobby.transform, "Text_Hint", new Vector2(0f, -315f), new Vector2(370f, 30f), 15, "", new Color(0.75f, 0.8f, 0.9f));

            // ---- Pause (Esc during a shift)
            GameObject pause = Panel(root.transform, "PausePanel", Vector2.zero, new Vector2(420f, 400f), panelColour);
            Label(pause.transform, "Title", new Vector2(0f, 160f), new Vector2(400f, 50f), 34, "PAUSED", new Color(1f, 0.92f, 0.5f));
            UiButton("Button_Resume", pause.transform, new Vector2(0f, 90f), new Vector2(320f, 46f), "Resume", go);
            UiButton("Button_Settings", pause.transform, new Vector2(0f, 34f), new Vector2(320f, 44f), "Settings", neutral);
            UiButton("Button_EndShift", pause.transform, new Vector2(0f, -22f), new Vector2(320f, 44f), "End the shift now (host)", neutral);
            UiButton("Button_Leave", pause.transform, new Vector2(0f, -78f), new Vector2(320f, 44f), "Leave game", danger);
            UiButton("Button_Quit", pause.transform, new Vector2(0f, -134f), new Vector2(320f, 44f), "Quit", danger);

            // ---- Settings
            GameObject settings = Panel(root.transform, "SettingsPanel", Vector2.zero, new Vector2(600f, 620f), new Color(0.07f, 0.08f, 0.11f, 0.96f));
            Label(settings.transform, "Title", new Vector2(0f, 275f), new Vector2(560f, 44f), 30, "SETTINGS", new Color(1f, 0.92f, 0.5f));
            SliderRow(settings.transform, "Sensitivity", 225f);
            SliderRow(settings.transform, "Fov", 170f);
            SliderRow(settings.transform, "Master", 115f);
            SliderRow(settings.transform, "Voice", 60f);
            SliderRow(settings.transform, "Bob", 5f);
            ToggleRow(settings.transform, "Toggle_Hands", -45f, "Show your hands in first person");
            ToggleRow(settings.transform, "Toggle_OpenMic", -80f, "Open mic (talk without holding the key)");
            ToggleRow(settings.transform, "Toggle_HideDrawings", -115f, "Hide custom drawings (normal faces, on your screen only)");
            UiButton("Button_PttKey", settings.transform, new Vector2(0f, -165f), new Vector2(360f, 40f), "Push-to-talk key: T", neutral);
            Label(settings.transform, "Help", new Vector2(0f, -212f), new Vector2(560f, 40f), 14,
                "Voice chat needs Steam. The host can kick players from the lobby list.", new Color(0.7f, 0.75f, 0.85f));
            UiButton("Button_Back", settings.transform, new Vector2(0f, -262f), new Vector2(200f, 44f), "Back", go);
            settings.SetActive(false);

            MenuController controller = root.AddComponent<MenuController>();
            SetProperty(controller, "mainPanel", p => p.objectReferenceValue = main);
            SetProperty(controller, "lobbyPanel", p => p.objectReferenceValue = lobby);
            SetProperty(controller, "pausePanel", p => p.objectReferenceValue = pause);
            SetProperty(controller, "settingsPanel", p => p.objectReferenceValue = settings);
            lobby.SetActive(false);
            pause.SetActive(false);

            foreach (Text t in root.GetComponentsInChildren<Text>(true))
            {
                if (_font != null)
                    t.font = _font;
            }
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                t.gameObject.layer = 5;
        }

        private static GameObject Panel(Transform parent, string name, Vector2 position, Vector2 size, Color colour, bool fullScreen = false)
        {
            var panel = new GameObject(name, typeof(RectTransform));
            panel.transform.SetParent(parent, false);
            var rt = (RectTransform)panel.transform;
            if (fullScreen)
            {
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = rt.offsetMax = Vector2.zero;
            }
            else
            {
                rt.anchoredPosition = position;
                rt.sizeDelta = size;
            }
            panel.AddComponent<Image>().color = colour;
            return panel;
        }

        private static Text Label(Transform parent, string name, Vector2 position, Vector2 size, int fontSize, string text, Color colour)
        {
            Text t = UiText(name, parent, position, size, fontSize, colour);
            t.text = text;
            t.supportRichText = true;
            return t;
        }

        private static InputField Input(Transform parent, string name, Vector2 position, Vector2 size, string placeholder)
        {
            GameObject go = DefaultControls.CreateInputField(_uiResources);
            go.name = name;
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
            go.transform.Find("Placeholder").GetComponent<Text>().text = placeholder;
            foreach (Text t in go.GetComponentsInChildren<Text>(true))
                t.fontSize = 20;
            return go.GetComponent<InputField>();
        }

        private static void SliderRow(Transform parent, string key, float y)
        {
            Text label = Label(parent, $"Label_{key}", new Vector2(0f, y + 14f), new Vector2(520f, 24f), 18, key, Color.white);
            label.alignment = TextAnchor.MiddleLeft;
            GameObject go = DefaultControls.CreateSlider(_uiResources);
            go.name = $"Slider_{key}";
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition = new Vector2(0f, y - 10f);
            rt.sizeDelta = new Vector2(520f, 20f);
        }

        private static void ToggleRow(Transform parent, string name, float y, string text)
        {
            GameObject go = DefaultControls.CreateToggle(_uiResources);
            go.name = name;
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchoredPosition = new Vector2(0f, y);
            rt.sizeDelta = new Vector2(520f, 26f);
            Text label = go.GetComponentInChildren<Text>();
            label.text = text;
            label.fontSize = 17;
            label.color = Color.white;
        }
    }
}
