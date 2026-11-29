using UnityEngine;

namespace PaperPushers.AI
{
    /// <summary>
    /// The Boss's senses as pure functions (PLAN P4.2) — unit-tested in edit mode. Raycasts and object lookups live in
    /// <see cref="BossPerception"/>; the maths lives here.
    /// </summary>
    public static class BossRules
    {
        /// <summary>
        /// Is <paramref name="target"/> inside the vision cone (horizontal angle only, so looking at someone lying
        /// down or up a step still counts)? Anyone within <paramref name="nearSense"/> is noticed in any direction.
        /// </summary>
        public static bool InVisionCone(Vector3 eye, Vector3 forward, Vector3 target, float fullAngleDegrees, float range, float nearSense)
        {
            Vector3 to = target - eye;
            Vector3 flat = new Vector3(to.x, 0f, to.z);
            float distance = flat.magnitude;
            if (distance <= nearSense)
                return true;
            if (distance > range)
                return false;
            Vector3 flatForward = new Vector3(forward.x, 0f, forward.z);
            if (flatForward.sqrMagnitude < 1e-6f)
                return false;
            return Vector3.Angle(flatForward, flat) <= fullAngleDegrees * 0.5f;
        }

        /// <summary>How clearly he sees someone (0.25 at the edge of his range … 1 up close). Scales suspicion gain.</summary>
        public static float Visibility(float distance, float range) =>
            range <= 0f ? 1f : Mathf.Clamp(1f - distance / range, 0.25f, 1f);

        /// <summary>How loud a noise is where he stands: distance falloff, then each wall in between muffles it.</summary>
        public static float Heard(float loudness, float distance, int wallsBetween, float hearingRange, float wallAttenuation)
        {
            if (loudness <= 0f || hearingRange <= 0f)
                return 0f;
            float falloff = Mathf.Clamp01(1f - distance / hearingRange);
            return loudness * falloff * Mathf.Pow(Mathf.Clamp01(wallAttenuation), Mathf.Max(0, wallsBetween));
        }

        /// <summary>GDD §5.2: suspicious = forbidden task, contraband or forbidden zone — unless Looking Busy.</summary>
        public static bool IsSuspicious(bool doingForbiddenTask, bool holdingContraband, bool inForbiddenZone, bool lookingBusy) =>
            !lookingBusy && (doingForbiddenTask || holdingContraband || inForbiddenZone);

        /// <summary>0 at 09:00 → 1 at 17:00: he walks faster and checks more often as clock-out approaches.</summary>
        public static float Escalation(float minutesOfDay) => Mathf.Clamp01((minutesOfDay - 9f * 60f) / (8f * 60f));

        /// <summary>
        /// One step of the suspicion meter: rises while he sees slacking (<paramref name="visibility"/> &gt; 0), decays
        /// otherwise. Clamped to 0–1.
        /// </summary>
        public static float StepSuspicion(float current, float visibility, float gainPerSecond, float decayPerSecond, float dt)
        {
            float next = visibility > 0f ? current + gainPerSecond * visibility * dt : current - decayPerSecond * dt;
            return Mathf.Clamp01(next);
        }

        /// <summary>Close enough (horizontally) to count as being there.</summary>
        public static bool Near(Vector3 a, Vector3 b, float radius)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return dx * dx + dz * dz <= radius * radius;
        }
    }
}
