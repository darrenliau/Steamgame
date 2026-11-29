using System;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

namespace PaperPushers.Player
{
    /// <summary>
    /// Whole-body pose while doing something (tasks set it via TaskDefinition.WorkPose). The CharacterAnimator
    /// plays the matching animation; values are stored in assets, so only append.
    /// </summary>
    public enum PoseType
    {
        Normal = 0,
        /// <summary>Lying down (Power Nap).</summary>
        Sleeping = 1,
        /// <summary>Hands busy at something in front (copier, microwave…).</summary>
        Working = 2,
        /// <summary>Kneeling and fiddling (fixing, hiding under a desk).</summary>
        Kneeling = 3,
        Sitting = 4,
        /// <summary>Standing and talking with gestures (Boss lectures, gossip).</summary>
        Talking = 5,
        /// <summary>Fake-typing at a desk (Look Busy, P4.4): the Boss ignores you.</summary>
        LookingBusy = 6,
    }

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
