using UnityEngine;

namespace PaperPushers.Interaction
{
    /// <summary>Pure carrying rules (host-validated, unit-tested).</summary>
    public static class CarryRules
    {
        /// <summary>Heavy items need this many players holding them before they lift.</summary>
        public const int HeavyHolders = 2;
        /// <summary>Carriers of a heavy item move at this fraction of normal speed (and can't sprint).</summary>
        public const float HeavySpeedMultiplier = 0.6f;
        /// <summary>If two carriers get further apart than this, the heavy item drops.</summary>
        public const float HeavyBreakDistance = 3f;
        /// <summary>Someone holding a corner of an unlifted heavy item lets go if they wander this far away.</summary>
        public const float CornerLetGoDistance = InteractionRules.Reach + 1.5f;

        public static bool CanGrab(bool carrierHandsFull, bool carrierAlreadyHoldsThis, bool isHeavy, int currentHolders)
        {
            if (carrierHandsFull || carrierAlreadyHoldsThis)
                return false;
            return isHeavy ? currentHolders < HeavyHolders : currentHolders == 0;
        }

        public static bool IsLifted(bool isHeavy, int holders) =>
            holders > 0 && (!isHeavy || holders >= HeavyHolders);

        public static bool HeavyCarryBroken(Vector3 carrierA, Vector3 carrierB) =>
            (carrierA - carrierB).sqrMagnitude > HeavyBreakDistance * HeavyBreakDistance;
    }
}
