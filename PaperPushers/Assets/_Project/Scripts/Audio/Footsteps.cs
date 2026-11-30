using PaperPushers.Player;
using UnityEngine;

namespace PaperPushers.Audio
{
    /// <summary>Footstep sounds for any character, paced by how fast they're actually moving (PLAN P7.3).</summary>
    public class Footsteps : MonoBehaviour
    {
        [SerializeField] private CharacterAnimator body;

        private float _next;

        private void Update()
        {
            if (body == null)
                return;
            float speed = body.Speed;
            if (speed < 0.6f || !body.Grounded)
            {
                _next = Time.time + 0.1f;
                return;
            }
            if (Time.time < _next)
                return;
            float run = Mathf.Clamp01((speed - 1.5f) / 5f);
            _next = Time.time + Mathf.Lerp(0.5f, 0.28f, run);
            Sfx.PlayAt(SfxId.Footstep, transform.position, Mathf.Lerp(0.3f, 0.55f, run), 12f);
        }
    }
}
