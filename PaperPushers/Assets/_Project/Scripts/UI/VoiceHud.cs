using FishNet;
using PaperPushers.Voice;
using UnityEngine;
using UnityEngine.UI;

namespace PaperPushers.UI
{
    /// <summary>
    /// Voice HUD (PLAN P5): "TALKING" while you transmit, "ON THE PA" / "ON THE PHONE", and a notice when voice isn't
    /// available (local games — voice needs Steam). Reads state only.
    /// </summary>
    public class VoiceHud : MonoBehaviour
    {
        [SerializeField] private Text statusText;
        [SerializeField] private float noticeSeconds = 3f;

        private string _notice = string.Empty;
        private float _noticeUntil;

        /// <summary>What the status line shows (tests).</summary>
        public static string Shown { get; private set; } = string.Empty;

        private void OnEnable() => VoiceChat.Notice += OnNotice;
        private void OnDisable() => VoiceChat.Notice -= OnNotice;

        private void OnNotice(string text)
        {
            _notice = text;
            _noticeUntil = Time.time + noticeSeconds;
        }

        private void LateUpdate()
        {
            VoiceChat me = VoiceChat.Local;
            string text = string.Empty;
            if (InstanceFinder.IsClientStarted && me != null)
            {
                if (me.OnPa)
                    text = me.Transmitting ? "ON THE PA — everyone hears you" : "ON THE PA (hold talk to speak)";
                else if (me.Line != 0)
                    text = "ON THE PHONE";
                if (me.Transmitting && !me.OnPa)
                    text = text.Length > 0 ? text + " · TALKING" : "● TALKING";
                if (text.Length == 0 && Time.time < _noticeUntil)
                    text = _notice;
            }
            Shown = text;
            if (statusText == null)
                return;
            bool show = text.Length > 0;
            if (statusText.enabled != show)
                statusText.enabled = show;
            if (show && statusText.text != text)
                statusText.text = text;
        }
    }
}
