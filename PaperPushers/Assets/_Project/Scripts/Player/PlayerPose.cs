using System;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

namespace PaperPushers.Player
{
    public enum PoseType { Normal, Sleeping }

    /// <summary>
    /// Synced body pose (e.g. lying down while napping). The host sets it; every client tilts the visual.
    /// Only the "Visual" child moves — the collider and camera stay put.
    /// </summary>
    public class PlayerPose : NetworkBehaviour
    {
        [SerializeField] private Transform visual;
        [SerializeField] private Vector3 sleepingEuler = new Vector3(-80f, 0f, 0f); // on its back

        private readonly SyncVar<PoseType> _pose = new SyncVar<PoseType>(PoseType.Normal);

        public PoseType Pose => _pose.Value;

        public event Action<PoseType> PoseChanged;

        private void Awake() => _pose.OnChange += OnPoseChanged;
        private void OnDestroy() => _pose.OnChange -= OnPoseChanged;

        public override void OnStartClient()
        {
            base.OnStartClient();
            Apply(_pose.Value);
        }

        /// <summary>Host only.</summary>
        public void ServerSetPose(PoseType pose)
        {
            if (!IsServerInitialized)
            {
                Debug.LogWarning("[PlayerPose] ServerSetPose called on a client — ignored.");
                return;
            }
            _pose.Value = pose;
        }

        private void OnPoseChanged(PoseType previous, PoseType next, bool asServer)
        {
            Apply(next);
            PoseChanged?.Invoke(next);
        }

        private void Apply(PoseType pose)
        {
            if (visual == null)
                return;
            visual.localRotation = pose == PoseType.Sleeping ? Quaternion.Euler(sleepingEuler) : Quaternion.identity;
        }
    }
}
