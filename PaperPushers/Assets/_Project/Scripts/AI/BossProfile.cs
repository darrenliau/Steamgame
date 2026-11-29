using UnityEngine;

namespace PaperPushers.AI
{
    /// <summary>
    /// Boss tuning (PLAN Phase 4): speeds, senses, suspicion, catching and penalties. Data, not code — the asset
    /// lives in Assets/_Project/Data/Boss. Values ending in "At5pm" are what the base value escalates to by 17:00.
    /// </summary>
    [CreateAssetMenu(menuName = "Paper Pushers/Boss Profile", fileName = "Boss")]
    public class BossProfile : ScriptableObject
    {
        [Header("Movement (m/s)")]
        public float patrolSpeed = 1.6f;
        public float patrolSpeedAt5pm = 2.4f;
        public float investigateSpeed = 2.4f;
        [Tooltip("Hurrying to a snitch tip.")]
        public float tipSpeed = 3f;
        [Tooltip("Chasing someone he caught slacking. Players walk at 4 and sprint at 6.5, so you can run — but he remembers.")]
        public float chaseSpeed = 3.6f;

        [Header("Patrol")]
        [Tooltip("Seconds he stands and looks around at each waypoint.")]
        public float waypointDwell = 2.5f;
        public float waypointDwellAt5pm = 1f;
        [Tooltip("How close (m) counts as having arrived somewhere.")]
        public float arriveRadius = 0.6f;

        [Header("Vision")]
        [Tooltip("Full width of the vision cone in degrees.")]
        public float visionAngle = 110f;
        public float visionRange = 13f;
        public float visionRangeAt5pm = 16f;
        [Tooltip("Anyone this close is noticed whatever way he faces.")]
        public float nearSense = 1.8f;
        public float eyeHeight = 1.6f;

        [Header("Hearing")]
        [Tooltip("Noise of loudness 1 fades to nothing at this distance.")]
        public float hearingRange = 22f;
        [Tooltip("Each wall between him and a noise multiplies its loudness by this.")]
        [Range(0f, 1f)] public float wallAttenuation = 0.45f;
        [Tooltip("Heard loudness that makes him go and look.")]
        public float investigateThreshold = 0.08f;
        [Tooltip("Suspicion added per unit of heard loudness.")]
        public float noiseSuspicion = 0.6f;
        [Tooltip("Noise alone can't fill the meter past this — he has to see you to confront you.")]
        [Range(0f, 1f)] public float noiseSuspicionCap = 0.9f;

        [Header("Suspicion (0–1 meter)")]
        [Tooltip("Per second while he sees someone slacking up close (scaled down with distance).")]
        public float suspicionGain = 0.9f;
        public float suspicionGainAt5pm = 1.5f;
        [Tooltip("Per second while he sees nothing suspicious.")]
        public float suspicionDecay = 0.12f;

        [Header("Investigate / confront / lecture")]
        public float investigateLookSeconds = 3f;
        public float investigateTimeout = 25f;
        [Tooltip("Within this distance of someone he's confronting, he catches them.")]
        public float catchRange = 1.6f;
        [Tooltip("Stopping the forbidden act this long before he reaches you doesn't save you.")]
        public float evidenceGrace = 2f;
        public float confrontTimeout = 15f;
        public float lectureSeconds = 3.5f;

        [Header("Penalties")]
        [Tooltip("Points lost when caught for something without a task value (contraband, forbidden zone).")]
        public int defaultPenaltyPoints = 5;
        public int warningsForHr = 3;
        public float hrSeconds = 25f;
        [Tooltip("After a lecture or HR meeting you can't be caught again for this long.")]
        public float immunitySeconds = 6f;

        [Header("Snitch & distract")]
        public float snitchCooldown = 90f;
        public float distractCooldown = 60f;
        public float distractSeconds = 12f;

        public float Escalated(float at9am, float at5pm, float escalation01) => Mathf.Lerp(at9am, at5pm, Mathf.Clamp01(escalation01));
    }
}
