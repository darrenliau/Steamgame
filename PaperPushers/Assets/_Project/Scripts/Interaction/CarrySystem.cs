using FishNet.Object;
using FishNet.Object.Synchronizing;
using PaperPushers.Player;
using UnityEngine;

namespace PaperPushers.Interaction
{
    /// <summary>
    /// What this player is carrying (one item at a time). E on an item picks it up (through the Interactor),
    /// Q drops it. The host decides; <see cref="Held"/> is synced so everyone can show the carry pose.
    /// </summary>
    public class CarrySystem : NetworkBehaviour
    {
        [Tooltip("Where carried items sit (in front of the chest).")]
        [SerializeField] private Transform handSocket;

        private readonly SyncVar<NetworkItem> _held = new SyncVar<NetworkItem>();

        /// <summary>The item this player has hold of (may be a not-yet-lifted heavy item).</summary>
        public NetworkItem Held => _held.Value;
        public Transform HandSocket
        {
            get
            {
                // The carrier sees the item in their first-person (viewmodel) hands; everyone else at the body's socket.
                if (IsOwner)
                {
                    FirstPersonView fpv = GetComponent<FirstPersonView>();
                    if (fpv != null && fpv.ViewmodelActive && fpv.ViewmodelHandSocket != null)
                        return fpv.ViewmodelHandSocket;
                }
                return handSocket != null ? handSocket : transform;
            }
        }
        /// <summary>The socket in front of the real body (what other players see).</summary>
        public Transform BodyHandSocket => handSocket != null ? handSocket : transform;

        /// <summary>Actually carrying something off the ground.</summary>
        public bool IsCarrying => Held != null && Held.IsLifted;

        /// <summary>Movement speed factor (heavy items slow both carriers).</summary>
        public float SpeedMultiplier => IsCarrying && Held.IsHeavy ? CarryRules.HeavySpeedMultiplier : 1f;
        public bool CanSprint => !(IsCarrying && Held.IsHeavy);

        private void Update()
        {
            if (IsOwner && Held != null && PlayerInputReader.DropPressed)
                RpcDrop();
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            ServerDrop();
        }

        [ServerRpc]
        private void RpcDrop() => ServerDrop();

        /// <summary>Host: try to take hold of an item. Public for tests.</summary>
        public bool ServerTryPickUp(NetworkItem item)
        {
            if (item == null || !item.IsSpawned)
                return false;
            if (Held != null || !item.ServerAddHolder(this))
            {
                Debug.Log($"[Carry] Client {OwnerId} can't take {item.DisplayName} (hands full or already taken)");
                return false;
            }
            _held.Value = item;
            return true;
        }

        /// <summary>Host: let go of whatever we hold (thrown gently forward).</summary>
        public void ServerDrop()
        {
            NetworkItem item = Held;
            if (item == null)
                return;
            item.ServerRemoveHolder(this, transform.forward * 1.5f + Vector3.up * 1f);
            _held.Value = null;
        }

        /// <summary>Host: the item was used up or released by someone else.</summary>
        internal void ServerForget(NetworkItem item)
        {
            if (Held == item)
                _held.Value = null;
        }
    }
}
