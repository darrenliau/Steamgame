using System.Collections.Generic;
using UnityEngine;

namespace PaperPushers.AI
{
    /// <summary>
    /// A place workers mustn't be (the Boss's office). The Boss treats anyone he sees inside as slacking
    /// (ARCHITECTURE §6.4). A plain box — no physics, so it never blocks anything.
    /// </summary>
    public class ForbiddenZone : MonoBehaviour
    {
        [SerializeField] private Vector3 size = new Vector3(4f, 3f, 4f);
        [SerializeField] private string label = "Boss's office";

        private static readonly List<ForbiddenZone> All = new List<ForbiddenZone>();

        public string Label => label;
        public Bounds Bounds => new Bounds(transform.position, size);

        private void OnEnable() => All.Add(this);
        private void OnDisable() => All.Remove(this);

        public bool Contains(Vector3 worldPosition)
        {
            Bounds b = Bounds;
            return worldPosition.x >= b.min.x && worldPosition.x <= b.max.x &&
                   worldPosition.z >= b.min.z && worldPosition.z <= b.max.z &&
                   worldPosition.y >= b.min.y - 0.5f && worldPosition.y <= b.max.y;
        }

        /// <summary>The zone containing this point, or null.</summary>
        public static ForbiddenZone At(Vector3 worldPosition)
        {
            foreach (ForbiddenZone z in All)
            {
                if (z != null && z.Contains(worldPosition))
                    return z;
            }
            return null;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.2f, 0.2f, 0.25f);
            Gizmos.DrawCube(transform.position, size);
        }
    }
}
