using PaperPushers.Interaction;
using PaperPushers.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace PaperPushers.UI
{
    /// <summary>
    /// Centre-screen prompt ("Hold [E] Power Nap"), hold-progress ring and a short toast ("+10 Slack Points").
    /// Reads the local <see cref="Interactor"/>; listens to <see cref="TaskStation.LocalTaskCompleted"/>.
    /// The canvas is Screen Space – Camera on whichever camera is active, so test recordings include it.
    /// </summary>
    public class InteractionHud : MonoBehaviour
    {
        [SerializeField] private Canvas canvas;
        [SerializeField] private Text promptText;
        [SerializeField] private Image progressRing;
        [SerializeField] private Text toastText;
        [SerializeField] private float toastSeconds = 2.5f;

        private float _toastUntil;

        /// <summary>Latest toast message (for tests/bots).</summary>
        public static string LastToast { get; private set; }

        private void OnEnable() => TaskStation.LocalTaskCompleted += OnTaskCompleted;
        private void OnDisable() => TaskStation.LocalTaskCompleted -= OnTaskCompleted;

        private void Start()
        {
            SetVisible(promptText, false);
            SetVisible(progressRing, false);
            SetVisible(toastText, false);
        }

        private void LateUpdate()
        {
            // Draw through the first-person overlay camera when hands are showing, so the hands never cover the HUD.
            Camera cam = Player.FirstPersonView.ActiveOverlay != null ? Player.FirstPersonView.ActiveOverlay : Camera.main;
            if (canvas != null)
            {
                canvas.renderMode = cam != null ? RenderMode.ScreenSpaceCamera : RenderMode.ScreenSpaceOverlay;
                canvas.worldCamera = cam;
                canvas.planeDistance = 0.3f;
            }

            Interactor local = Interactor.Local;
            IInteractable focus = local != null ? local.Focus : null;
            // Show the prompt even when it can't be used yet (greyed, e.g. "Microwave Fish (needs Fish)").
            bool show = focus != null;
            bool usable = show && focus.CanInteract(local);
            SetVisible(promptText, show);
            if (show)
            {
                promptText.text = usable
                    ? (focus.Kind == InteractionKind.Hold ? "Hold [E]  " : "[E]  ") + focus.GetPrompt(local)
                    : focus.GetPrompt(local);
                promptText.color = usable ? Color.white : new Color(0.75f, 0.75f, 0.75f, 0.85f);
            }

            bool ring = usable && local.IsHolding;
            SetVisible(progressRing, ring);
            if (ring)
                progressRing.fillAmount = local.HoldProgress;

            if (toastText != null && toastText.enabled)
            {
                float left = _toastUntil - Time.time;
                if (left <= 0f)
                    SetVisible(toastText, false);
                else
                {
                    Color c = toastText.color;
                    c.a = Mathf.Clamp01(left / 0.5f);
                    toastText.color = c;
                }
            }
        }

        private void OnTaskCompleted(string taskName, int points)
        {
            LastToast = $"{taskName}  +{points} Slack Points";
            if (toastText == null)
                return;
            toastText.text = LastToast;
            Color c = toastText.color;
            c.a = 1f;
            toastText.color = c;
            SetVisible(toastText, true);
            _toastUntil = Time.time + toastSeconds;
        }

        private static void SetVisible(Graphic g, bool visible)
        {
            if (g != null && g.enabled != visible)
                g.enabled = visible;
        }
    }
}
