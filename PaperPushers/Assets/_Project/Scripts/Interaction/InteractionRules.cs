using System.Collections.Generic;
using UnityEngine;

namespace PaperPushers.Interaction
{
    /// <summary>Pure validation rules used by the host (unit-tested in edit mode).</summary>
    public static class InteractionRules
    {
        /// <summary>How far the client may aim (metres from the eye to the nearest point of the target).</summary>
        public const float Reach = 2.5f;

        /// <summary>
        /// Extra reach the host allows: movement is client-authoritative, so the host sees the player's
        /// position a little late.
        /// </summary>
        public const float HostSlack = 0.75f;

        public readonly struct Hit
        {
            public readonly float Distance;
            /// <summary>The collider belongs to the target or to the interacting player — not an obstacle.</summary>
            public readonly bool IgnoreForSightLine;
            public readonly bool IsTrigger;

            public Hit(float distance, bool ignoreForSightLine, bool isTrigger = false)
            {
                Distance = distance;
                IgnoreForSightLine = ignoreForSightLine;
                IsTrigger = isTrigger;
            }
        }

        public static bool WithinReach(Vector3 eye, Vector3 closestPointOnTarget, float reach) =>
            (closestPointOnTarget - eye).sqrMagnitude <= reach * reach;

        /// <summary>
        /// True if nothing solid lies between the eye and the target point. <paramref name="hits"/> are all
        /// raycast hits along that line (any order).
        /// </summary>
        public static bool LineOfSightClear(IEnumerable<Hit> hits, float distanceToTarget)
        {
            const float Epsilon = 0.01f;
            foreach (Hit h in hits)
            {
                if (h.IgnoreForSightLine || h.IsTrigger)
                    continue;
                if (h.Distance < distanceToTarget - Epsilon)
                    return false;
            }
            return true;
        }
    }
}
