using FishNet;
using PaperPushers.AI;
using PaperPushers.Match;
using PaperPushers.Player;
using UnityEngine;
using UnityEngine.UI;

namespace PaperPushers.UI
{
    /// <summary>
    /// Boss HUD (PLAN P4.3–P4.5): the "SEE ME IN MY OFFICE" banner when anyone is caught, announcements (fire alarm,
    /// snitching, false tips), your warnings, the lecture / HR countdown and the Look Busy hint. Listens to gameplay
    /// events and reads synced state; never calls gameplay.
    /// </summary>
    public class BossAlertsHud : MonoBehaviour
    {
        [SerializeField] private Text bannerText;
        [SerializeField] private Text statusText;
        [SerializeField] private Text hintText;
        [SerializeField] private float bannerSeconds = 4f;

        private float _bannerUntil;

        /// <summary>Last banner shown (tests/bots).</summary>
        public static string LastBanner { get; private set; } = string.Empty;

        private void OnEnable()
        {
            PenaltySystem.Caught += OnCaught;
            PenaltySystem.Announced += Show;
            BossAI.Announced += Show;
        }

        private void OnDisable()
        {
            PenaltySystem.Caught -= OnCaught;
            PenaltySystem.Announced -= Show;
            BossAI.Announced -= Show;
        }

        private void OnCaught(CatchReport r)
        {
            string team = r.Team != TeamId.None ? $"  {TeamManager.NameOf(r.Team)} -{r.PointsLost}" : string.Empty;
            string second = r.SentToHr
                ? $"{r.Name}: warning {r.Warnings}/{r.WarningsForHr} — HR meeting!"
                : $"{r.Name} ({r.Reason}){team}  ·  warning {r.Warnings}/{r.WarningsForHr}";
            Show($"SEE ME IN MY OFFICE, {r.Name.ToUpperInvariant()}!\n<size=24>{second}</size>");
        }

        private void Show(string text)
        {
            LastBanner = text;
            _bannerUntil = Time.time + bannerSeconds;
            if (bannerText != null)
                bannerText.text = text;
        }

        private void LateUpdate()
        {
            bool connected = InstanceFinder.IsClientStarted;
            Set(bannerText, connected && Time.time < _bannerUntil, bannerText != null ? bannerText.text : string.Empty);

            PlayerDiscipline me = LookBusy.Local != null ? LookBusy.Local.GetComponent<PlayerDiscipline>() : null;
            string status = string.Empty;
            if (me != null)
            {
                if (me.Locked)
                    status = me.InHr
                        ? $"HR MEETING — {Mathf.CeilToInt(me.LockSecondsLeft)} s"
                        : "Being told off…";
                else if (me.Warnings > 0)
                    status = $"Warnings: {me.Warnings}/{(PenaltySystem.Instance != null ? PenaltySystem.Instance.Profile.warningsForHr : 3)}";
            }
            Set(statusText, connected && status.Length > 0, status);

            LookBusy busy = LookBusy.Local;
            string hint = busy == null ? string.Empty
                : busy.Active ? "Looking busy… (release F)"
                : busy.CanLookBusyHere ? "Hold [F] Look Busy"
                : string.Empty;
            Set(hintText, connected && hint.Length > 0, hint);
        }

        private static void Set(Text t, bool visible, string text)
        {
            if (t == null)
                return;
            if (t.enabled != visible)
                t.enabled = visible;
            if (visible && t.text != text)
                t.text = text;
        }
    }
}
