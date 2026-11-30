using FishNet.Object;
using PaperPushers.Interaction;
using UnityEngine;

namespace PaperPushers.Player
{
    /// <summary>
    /// Look Busy (PLAN P4.4; GDD §5.2): hold F at a desk to fake-type. The Boss ignores you, but you can't move or do
    /// tasks. The owner asks; the host checks you're at a desk with empty hands and sets the synced pose.
    /// </summary>
    public class LookBusy : NetworkBehaviour
    {
        private PlayerPose _pose;
        private CarrySystem _carry;
        private Interactor _interactor;
        private PlayerDiscipline _discipline;
        private bool _requested;

        /// <summary>The local player's Look Busy (null until spawned).</summary>
        public static LookBusy Local { get; private set; }

        /// <summary>Everyone: this player is fake-typing (synced pose).</summary>
        public bool Active => _pose != null && _pose.Pose == PoseType.LookingBusy;

        /// <summary>Owner: holding F (movement stops at once, before the host's answer arrives).</summary>
        public bool Holding => IsOwner && _requested;

        /// <summary>Owner/host: could start looking busy right here, right now.</summary>
        public bool CanLookBusyHere =>
            LookBusySpot.Near(transform.position) &&
            (_carry == null || !_carry.IsCarrying) &&
            (_discipline == null || !_discipline.Locked) &&
            (_pose == null || _pose.Pose == PoseType.Normal || _pose.Pose == PoseType.LookingBusy);

        private void Awake()
        {
            _pose = GetComponent<PlayerPose>();
            _carry = GetComponent<CarrySystem>();
            _interactor = GetComponent<Interactor>();
            _discipline = GetComponent<PlayerDiscipline>();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            if (IsOwner)
                Local = this;
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
            if (Local == this)
                Local = null;
        }

        private void Update()
        {
            if (IsOwner)
            {
                // "Alt-tab": F while playing on a PC (or any task at a desk) drops it and goes straight to looking busy.
                if (PlayerInputReader.LookBusyHeld && !_requested && _interactor != null && _interactor.IsHolding && LookBusySpot.Near(transform.position))
                    _interactor.CancelHold();
                bool want = PlayerInputReader.LookBusyHeld && (_requested || (CanLookBusyHere && (_interactor == null || !_interactor.IsHolding)));
                if (want != _requested)
                {
                    _requested = want;
                    RpcSetBusy(want);
                }
            }

            // Host: stop if they got frozen, picked something up or wandered off (e.g. teleported to HR).
            if (IsServerInitialized && Active &&
                ((_discipline != null && _discipline.Locked) || (_carry != null && _carry.IsCarrying) ||
                 !LookBusySpot.Near(transform.position, LookBusySpot.Reach + 0.6f)))
                ServerSetBusy(false);
        }

        [ServerRpc]
        private void RpcSetBusy(bool on) => ServerSetBusy(on);

        /// <summary>Host: start/stop looking busy. Returns false if not allowed here. Public for tests.</summary>
        public bool ServerSetBusy(bool on)
        {
            if (_pose == null)
                return false;
            if (!on)
            {
                if (Active)
                    _pose.ServerSetPose(PoseType.Normal);
                return true;
            }
            if (!CanLookBusyHere || (_interactor != null && _interactor.ServerHoldTarget != null))
            {
                Debug.Log($"[Boss] Client {OwnerId} can't look busy here");
                return false;
            }
            if (!Active)
            {
                _pose.ServerSetPose(PoseType.LookingBusy);
                Debug.Log($"[Boss] Client {OwnerId} is looking busy");
            }
            return true;
        }
    }
}
