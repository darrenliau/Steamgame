using System.Collections.Generic;
using UnityEngine;

namespace PaperPushers.Player
{
    /// <summary>A desk/PC where you can Look Busy (PLAN P4.4). Uses its collider to measure "near".</summary>
    public class LookBusySpot : MonoBehaviour
    {
        public const float Reach = 1.3f;

        private static readonly List<LookBusySpot> All = new List<LookBusySpot>();
        private Collider _collider;

        private void Awake() => _collider = GetComponent<Collider>();
        private void OnEnable() => All.Add(this);
        private void OnDisable() => All.Remove(this);

        /// <summary>Horizontal distance from a point to this desk's edge.</summary>
        public float Distance(Vector3 point)
        {
            Vector3 closest = _collider != null && _collider.enabled ? _collider.ClosestPoint(point) : transform.position;
            float dx = closest.x - point.x, dz = closest.z - point.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>Is there a desk within <paramref name="reach"/> of this point?</summary>
        public static bool Near(Vector3 point, float reach = Reach)
        {
            foreach (LookBusySpot s in All)
            {
                if (s != null && s.Distance(point) <= reach)
                    return true;
            }
            return false;
        }
    }
}
