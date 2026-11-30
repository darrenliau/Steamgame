using System.Collections;
using System.Linq;
using NUnit.Framework;
using PaperPushers.Appearance;
using PaperPushers.Diagnostics;
using PaperPushers.Match;
using PaperPushers.Networking;
using PaperPushers.Player;
using PaperPushers.UI;
using PaperPushers.Voice;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace PaperPushers.Tests
{
    /// <summary>
    /// P7.2: a new player's whole trip through the real menus, clicking buttons only — main menu → host a local test →
    /// lobby (you're listed with your team) → ready → settings → start the shift → Esc pauses → resume → leave →
    /// back at the main menu. The debug menu stays hidden. Records TestResults/Captures/Menus.
    /// </summary>
    public class Phase7MenuTests : InputTestFixture
    {
        private const string SceneName = "Office_PaperclipCo";
        private const int Fps = 30;

        private Keyboard _keyboard;
        private FrameRecorder _recorder;
        private float _sensitivityBefore;
        private bool _hideBefore;
        private bool _hadSensitivity;

        public override void Setup()
        {
            base.Setup();
            _keyboard = InputSystem.AddDevice<Keyboard>();
            _keyboard.MakeCurrent();
            _hadSensitivity = PlayerPrefs.HasKey("pp.mouseSensitivity");
            _sensitivityBefore = PlayerPrefs.GetFloat("pp.mouseSensitivity", GameSettings.DefaultSensitivity);
            _hideBefore = FaceStorage.HideCustomDrawings;
        }

        public override void TearDown()
        {
            if (_hadSensitivity)
                PlayerPrefs.SetFloat("pp.mouseSensitivity", _sensitivityBefore);
            else
                PlayerPrefs.DeleteKey("pp.mouseSensitivity");
            FaceStorage.HideCustomDrawings = _hideBefore;
            if (_recorder != null)
            {
                _recorder.StopRecording();
                Object.Destroy(_recorder.gameObject);
            }
            if (ConnectionManager.Instance != null)
                ConnectionManager.Instance.Disconnect();
            Time.captureFramerate = 0;
            Application.targetFrameRate = -1;
            base.TearDown();
        }

        [UnityTest]
        public IEnumerator HostPlayPauseAndLeaveWithTheRealMenus()
        {
            Time.captureFramerate = Fps;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = Fps;
            SceneManager.LoadScene(SceneName, LoadSceneMode.Single);
            yield return Frames(5);
            _recorder = FrameRecorder.Create(Checkpoint1Tests.CaptureDir("Menus"), FrameRecorder.CaptureSource.MainCamera, fps: 10f);
            _recorder.StartRecording();

            MenuController menu = MenuController.Instance;
            Assert.That(menu, Is.Not.Null, "scene has the menus");
            Assert.That(menu.Current, Is.EqualTo(MenuController.Screen.Main), "starts on the main menu");
            Assert.That(Panel("MainPanel").activeSelf, Is.True);
            Assert.That(Object.FindAnyObjectByType<DevMenu>().Visible, Is.False, "debug menu hidden");
            Assert.That(Text("Text_SteamStatus").text, Is.Not.Empty, "explains Steam / local");
            yield return Frames(3);
            _recorder.Shot("01-main-menu");

            // ---- Host a local test → lobby.
            Click("Button_HostLocal");
            yield return WaitFor(() => VoiceChat.Local != null, 5f);
            yield return Frames(10);
            Assert.That(menu.Current, Is.EqualTo(MenuController.Screen.Lobby), "in the lobby");
            Assert.That(Panel("LobbyPanel").activeSelf, Is.True);
            Assert.That(Panel("MainPanel").activeSelf, Is.False);
            yield return WaitFor(() => Text("Row_0").text.Contains("(you)") && Text("Row_0").text.Contains("Accounts"), 3f);
            Assert.That(Text("Row_0").text, Does.Contain("(you)").And.Contain("Accounts"), $"you're listed with your team: '{Text("Row_0").text}'");
            int me = VoiceChat.Local.OwnerId;

            // ---- Ready up.
            Click("Button_Ready");
            yield return WaitFor(() => LobbyReady.Instance.IsReady(me), 2f);
            Assert.That(LobbyReady.Instance.IsReady(me), Is.True, "ready");
            yield return WaitFor(() => Text("Row_0").text.Contains("✔"), 2f);
            Assert.That(Text("Row_0").text, Does.Contain("✔"), $"row shows ready: '{Text("Row_0").text}'");
            Assert.That(Text("Text_LobbyTitle").text, Does.Contain("1 ready"));
            _recorder.Shot("02-lobby-ready");

            // ---- Settings.
            Click("Button_Settings", "LobbyPanel");
            yield return Frames(3);
            Assert.That(menu.SettingsOpen, Is.True);
            Find<Slider>("Slider_Sensitivity").value = 0.2f;
            Find<Toggle>("Toggle_HideDrawings").isOn = !_hideBefore;
            yield return Frames(3);
            Assert.That(PlayerPrefs.GetFloat("pp.mouseSensitivity"), Is.EqualTo(0.2f).Within(0.001f), "sensitivity saved");
            Assert.That(FaceStorage.HideCustomDrawings, Is.EqualTo(!_hideBefore), "hide drawings saved");
            Assert.That(Text("Label_Sensitivity").text, Does.Contain("0.20"));
            _recorder.Shot("03-settings");
            Click("Button_Back");
            yield return Frames(3);
            Assert.That(menu.SettingsOpen, Is.False);

            // ---- Host starts the shift → the menus get out of the way.
            PlayerController.CaptureCursor();
            Click("Button_Start");
            yield return WaitFor(() => MatchController.Instance.Phase == MatchPhase.Briefing, 2f);
            Assert.That(MatchController.Instance.Phase, Is.EqualTo(MatchPhase.Briefing));
            yield return Frames(5);
            Assert.That(menu.Current, Is.EqualTo(MenuController.Screen.None), "playing: no menus");
            Assert.That(Panel("LobbyPanel").activeSelf, Is.False);

            // ---- Esc pauses; Resume returns.
            PressAndRelease(_keyboard.escapeKey, queueEventOnly: true);
            yield return Frames(5);
            Assert.That(menu.Current, Is.EqualTo(MenuController.Screen.Pause), "Esc: pause menu");
            Assert.That(Panel("PausePanel").activeSelf, Is.True);
            _recorder.Shot("04-pause-menu");
            Click("Button_Resume");
            yield return Frames(3);
            Assert.That(menu.Current, Is.EqualTo(MenuController.Screen.None), "resume");

            // ---- Leave → main menu.
            PressAndRelease(_keyboard.escapeKey, queueEventOnly: true);
            yield return Frames(5);
            Click("Button_Leave", "PausePanel");
            yield return WaitFor(() => !ConnectionManager.Instance.IsBusy, 5f);
            yield return Frames(10);
            Assert.That(menu.Current, Is.EqualTo(MenuController.Screen.Main), "back at the main menu");
            Assert.That(Panel("MainPanel").activeSelf, Is.True);
            _recorder.Shot("05-back-at-main-menu");
        }

        // ------------------------------------------------------------------ helpers

        private static GameObject Panel(string name) =>
            MenuController.Instance.GetComponentsInChildren<Transform>(true).First(t => t.name == name).gameObject;

        private static T Find<T>(string name, string under = null) where T : Component
        {
            Transform root = under != null ? Panel(under).transform : MenuController.Instance.transform;
            return root.GetComponentsInChildren<T>(true).First(c => c.name == name);
        }

        private static Text Text(string name) => Find<Text>(name);

        private static void Click(string button, string under = null)
        {
            Button b = Find<Button>(button, under);
            Assert.That(b.gameObject.activeInHierarchy, Is.True, $"{button} is showing");
            Assert.That(b.interactable, Is.True, $"{button} is clickable");
            b.onClick.Invoke();
        }

        private static IEnumerator WaitFor(System.Func<bool> condition, float seconds)
        {
            float deadline = Time.realtimeSinceStartup + seconds;
            while (!condition() && Time.realtimeSinceStartup < deadline)
                yield return null;
        }

        private static IEnumerator Frames(int count)
        {
            for (int i = 0; i < count; i++)
                yield return null;
        }
    }
}
