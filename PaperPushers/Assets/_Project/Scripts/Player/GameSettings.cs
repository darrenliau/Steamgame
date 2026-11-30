using UnityEngine;

namespace PaperPushers.Player
{
    /// <summary>
    /// General player settings (PLAN P7.2), saved in PlayerPrefs. Voice, field of view, hands and drawings have their
    /// own homes (VoiceSettings, FirstPersonView, FaceStorage); the settings screen shows them all.
    /// Automated runs (batch-mode tests, -autohost/-autojoin bots) always use the defaults, so a player's own
    /// settings on this PC can't change a test.
    /// </summary>
    public static class GameSettings
    {
        private const string SensitivityPref = "pp.mouseSensitivity";
        private const string MasterVolumePref = "pp.masterVolume";

        public const float DefaultSensitivity = 0.1f;
        public const float MinSensitivity = 0.02f;
        public const float MaxSensitivity = 0.4f;

        private static bool Automated =>
            Application.isBatchMode || Diagnostics.LaunchArgs.Has("-autohost") || Diagnostics.LaunchArgs.Get("-autojoin") != null;

        /// <summary>Degrees of turn per pixel of mouse movement — what the game uses (the default in automated runs).</summary>
        public static float MouseSensitivity
        {
            get => Automated ? DefaultSensitivity : SavedMouseSensitivity;
            set => SavedMouseSensitivity = value;
        }

        /// <summary>The player's saved choice (what the settings screen shows and edits).</summary>
        public static float SavedMouseSensitivity
        {
            get => Mathf.Clamp(PlayerPrefs.GetFloat(SensitivityPref, DefaultSensitivity), MinSensitivity, MaxSensitivity);
            set => PlayerPrefs.SetFloat(SensitivityPref, Mathf.Clamp(value, MinSensitivity, MaxSensitivity));
        }

        /// <summary>Everything you hear (0–1).</summary>
        public static float MasterVolume
        {
            get => Mathf.Clamp01(PlayerPrefs.GetFloat(MasterVolumePref, 1f));
            set
            {
                PlayerPrefs.SetFloat(MasterVolumePref, Mathf.Clamp01(value));
                AudioListener.volume = Mathf.Clamp01(value);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void ApplyOnStart() => AudioListener.volume = MasterVolume;
    }
}
