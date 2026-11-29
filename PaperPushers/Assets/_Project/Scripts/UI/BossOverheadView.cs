using PaperPushers.AI;
using UnityEngine;

namespace PaperPushers.UI
{
    /// <summary>
    /// Above the Boss's head on every client (PLAN P4.3): the suspicion meter, "?" while investigating, "!" while
    /// confronting, "!!" while lecturing. Reads the synced Boss state only.
    /// </summary>
    public class BossOverheadView : MonoBehaviour
    {
        [SerializeField] private BossAI boss;
        [SerializeField] private TextMesh icon;
        [SerializeField] private GameObject meter;
        [SerializeField] private Transform fill;
        [SerializeField] private float barWidth = 0.8f;

        private static readonly Color Curious = new Color(1f, 0.85f, 0.2f);
        private static readonly Color Angry = new Color(0.95f, 0.15f, 0.1f);

        /// <summary>What's showing (tests).</summary>
        public string Icon => icon != null && icon.gameObject.activeSelf ? icon.text : string.Empty;
        public bool MeterVisible => meter != null && meter.activeSelf;

        private void LateUpdate()
        {
            if (boss == null)
                return;
            BossState state = boss.State;
            float suspicion = Mathf.Clamp01(boss.Suspicion);

            string text = state switch
            {
                BossState.Investigate => "?",
                BossState.Confront => "!",
                BossState.Lecture => "!!",
                _ => string.Empty,
            };
            if (icon != null)
            {
                bool show = text.Length > 0;
                if (icon.gameObject.activeSelf != show)
                    icon.gameObject.SetActive(show);
                if (show)
                {
                    icon.text = text;
                    icon.color = state == BossState.Investigate ? Curious : Angry;
                }
            }

            bool meterOn = suspicion > 0.02f && state != BossState.Idle && state != BossState.Lecture;
            if (meter != null && meter.activeSelf != meterOn)
                meter.SetActive(meterOn);
            if (meterOn && fill != null)
            {
                Vector3 s = fill.localScale;
                s.x = Mathf.Max(0.001f, barWidth * suspicion);
                fill.localScale = s;
                Vector3 p = fill.localPosition;
                p.x = -barWidth * 0.5f + s.x * 0.5f;
                fill.localPosition = p;
                Renderer r = fill.GetComponent<Renderer>();
                if (r != null)
                {
                    var block = new MaterialPropertyBlock();
                    block.SetColor("_Color", Color.Lerp(Curious, Angry, suspicion));
                    r.SetPropertyBlock(block);
                }
            }
        }
    }
}
