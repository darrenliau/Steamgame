using System;
using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

namespace PaperPushers.Interaction
{
    /// <summary>
    /// A carryable item (ARCHITECTURE.md §6.3). Host-owned: only the host runs its physics (when dropped) and
    /// decides who holds it. Every client places it itself — at the carrier's hands while held (so the carrier
    /// sees no lag), otherwise smoothly at the host's synced resting pose. No network parenting involved.
    /// Heavy items need two holders before they lift and then ride between them.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class NetworkItem : NetworkBehaviour, IInteractable
    {
        [SerializeField] private ItemDefinition definition;
        [Tooltip("Debug label showing the item's name and flags (P2.2).")]
        [SerializeField] private TextMesh label;
        [SerializeField] private float syncInterval = 0.1f;

        private readonly SyncVar<CarrySystem> _holderA = new SyncVar<CarrySystem>();
        private readonly SyncVar<CarrySystem> _holderB = new SyncVar<CarrySystem>();
        private readonly SyncVar<Vector3> _position = new SyncVar<Vector3>();
        private readonly SyncVar<Quaternion> _rotation = new SyncVar<Quaternion>(Quaternion.identity);
        /// <summary>Whose item this is (each team has its own red stapler, P7.1). None = nobody's.</summary>
        private readonly SyncVar<Match.TeamId> _homeTeam = new SyncVar<Match.TeamId>(Match.TeamId.None);

        private static readonly List<NetworkItem> AllItems = new List<NetworkItem>();
        private Rigidbody _body;
        private Collider[] _colliders;
        private float _nextSync;
        private bool _wasAwake;

        /// <summary>Every live item (diagnostics, bots).</summary>
        public static IReadOnlyList<NetworkItem> All => AllItems;

        public ItemDefinition Definition => definition;
        public string DisplayName => definition != null ? definition.DisplayName : name;
        public Match.TeamId HomeTeam => _homeTeam.Value;

        /// <summary>Host: set by the spawner that made it.</summary>
        public void ServerSetHomeTeam(Match.TeamId team) => _homeTeam.Value = team;
        public bool IsHeavy => definition != null && definition.Has(ItemFlags.Heavy);
        public CarrySystem HolderA => _holderA.Value;
        public CarrySystem HolderB => _holderB.Value;
        public int HolderCount => (HolderA != null ? 1 : 0) + (HolderB != null ? 1 : 0);
        public bool IsLifted => CarryRules.IsLifted(IsHeavy, HolderCount);
        public bool IsHeldBy(CarrySystem c) => c != null && (HolderA == c || HolderB == c);

        /// <summary>Raised on every client (and host) when holders change.</summary>
        public event Action StateChanged;

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _colliders = GetComponentsInChildren<Collider>(true);
            _holderA.OnChange += (_, __, ___) => Refresh();
            _holderB.OnChange += (_, __, ___) => Refresh();
            _homeTeam.OnChange += (_, __, ___) => Refresh();
        }

        private void OnEnable() => AllItems.Add(this);
        private void OnDisable() => AllItems.Remove(this);

        public override void OnStartServer()
        {
            base.OnStartServer();
            _position.Value = transform.position;
            _rotation.Value = transform.rotation;
            Refresh();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            if (!IsServerInitialized)
            {
                _body.isKinematic = true; // clients never simulate items
                transform.SetPositionAndRotation(_position.Value, _rotation.Value);
            }
            Refresh();
        }

        // ------------------------------------------------------------------ IInteractable (pick up)

        public InteractionKind Kind => InteractionKind.Press;

        public bool CanInteract(Interactor who)
        {
            CarrySystem c = who != null ? who.GetComponent<CarrySystem>() : null;
            return c != null && IsSpawned && CarryRules.CanGrab(c.Held != null, IsHeldBy(c), IsHeavy, HolderCount);
        }

        public string GetPrompt(Interactor who)
        {
            if (!IsHeavy)
                return $"Pick up {DisplayName}";
            return HolderCount == 1 ? $"Help carry {DisplayName}" : $"Grab {DisplayName} (needs 2 people)";
        }

        public bool TryGetProgress(Interactor who, out float progress01)
        {
            progress01 = 0f;
            return false;
        }

        public void ServerInteract(Interactor who) => who.GetComponent<CarrySystem>()?.ServerTryPickUp(this);
        public void ServerHoldBegin(Interactor who) { }
        public void ServerHoldTick(Interactor who, float deltaTime) { }
        public void ServerHoldEnd(Interactor who) { }

        // ------------------------------------------------------------------ host API (called by CarrySystem)

        internal bool ServerAddHolder(CarrySystem carrier)
        {
            if (!CarryRules.CanGrab(carrier.Held != null, IsHeldBy(carrier), IsHeavy, HolderCount))
                return false;
            if (HolderA == null)
                _holderA.Value = carrier;
            else
                _holderB.Value = carrier;
            Refresh();
            Debug.Log($"[Carry] {DisplayName} grabbed by client {carrier.OwnerId} ({HolderCount} holder(s), lifted={IsLifted})");
            return true;
        }

        /// <summary>A holder lets go. A heavy item falls for everyone, so all holders let go.</summary>
        internal void ServerRemoveHolder(CarrySystem carrier, Vector3 throwVelocity)
        {
            bool wasLifted = IsLifted;
            Vector3 dropAt = transform.position;
            if (IsHeavy)
                ReleaseAll();
            else
            {
                if (HolderA == carrier) _holderA.Value = null;
                if (HolderB == carrier) _holderB.Value = null;
                carrier.ServerForget(this);
            }
            Refresh();
            if (wasLifted)
            {
                transform.position = dropAt;
                _body.linearVelocity = throwVelocity;
                _body.angularVelocity = Vector3.zero;
            }
            SyncPose();
            Debug.Log($"[Carry] {DisplayName} dropped by client {carrier.OwnerId} at {transform.position}");
        }

        /// <summary>Use the item up (e.g. the fish goes into the microwave).</summary>
        public void ServerConsume()
        {
            ReleaseAll();
            Debug.Log($"[Carry] {DisplayName} used up");
            Despawn();
        }

        private void ReleaseAll()
        {
            CarrySystem a = HolderA, b = HolderB;
            _holderA.Value = null;
            _holderB.Value = null;
            a?.ServerForget(this);
            b?.ServerForget(this);
        }

        private void FixedUpdate()
        {
            if (!IsServerInitialized)
                return;

            if (IsLifted && IsHeavy && HolderA != null && HolderB != null &&
                CarryRules.HeavyCarryBroken(HolderA.transform.position, HolderB.transform.position))
            {
                Debug.Log($"[Carry] {DisplayName}: carriers pulled apart — dropped");
                ServerRemoveHolder(HolderA, Vector3.zero);
                return;
            }
            if (!IsLifted && HolderCount == 1)
            {
                // Holding one corner of a heavy item: let go if you walk off.
                CarrySystem only = HolderA != null ? HolderA : HolderB;
                if (Vector3.Distance(only.transform.position, transform.position) > CarryRules.CornerLetGoDistance)
                    ServerRemoveHolder(only, Vector3.zero);
            }

            // Sync the resting pose while physics moves it (and once more when it settles).
            bool awake = !_body.isKinematic && !_body.IsSleeping();
            if ((awake && Time.time >= _nextSync) || (_wasAwake && !awake))
                SyncPose();
            _wasAwake = awake;
        }

        private void SyncPose()
        {
            _nextSync = Time.time + syncInterval;
            _position.Value = transform.position;
            _rotation.Value = transform.rotation;
        }

        // ------------------------------------------------------------------ every client

        private int _shownLayer = -1;

        /// <summary>The carrier sees their item on the first-person arms layer (no clipping); everyone else normally.</summary>
        private void UpdateLayer()
        {
            // Heavy items are shared by two carriers, so they stay in the world for everyone.
            bool inMyHands = IsLifted && !IsHeavy &&
                             ((HolderA != null && HolderA.IsOwner && IsViewmodel(HolderA)) ||
                              (HolderB != null && HolderB.IsOwner && IsViewmodel(HolderB)));
            int armsLayer = LayerMask.NameToLayer(Player.FirstPersonView.ArmsLayerName);
            int layer = inMyHands && armsLayer >= 0 ? armsLayer : 0;
            if (layer == _shownLayer)
                return;
            _shownLayer = layer;
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
                t.gameObject.layer = layer;
        }

        private static bool IsViewmodel(CarrySystem c)
        {
            Player.FirstPersonView fpv = c.GetComponent<Player.FirstPersonView>();
            return fpv != null && fpv.ViewmodelActive;
        }

        private void LateUpdate()
        {
            UpdateLayer();
            if (IsLifted)
            {
                // Heavy items sit between both carriers' real hands; light items at the carrier's socket (viewmodel for the carrier).
                Transform a = HolderA != null ? (IsHeavy ? HolderA.BodyHandSocket : HolderA.HandSocket) : null;
                Transform b = HolderB != null ? (IsHeavy ? HolderB.BodyHandSocket : HolderB.HandSocket) : null;
                if (a != null && b != null)
                {
                    Vector3 mid = (a.position + b.position) * 0.5f;
                    Vector3 across = b.position - a.position;
                    across.y = 0f;
                    Quaternion rot = across.sqrMagnitude > 0.01f
                        ? Quaternion.LookRotation(Vector3.Cross(across, Vector3.up), Vector3.up)
                        : a.rotation;
                    transform.SetPositionAndRotation(mid, rot);
                }
                else if (a != null || b != null)
                {
                    Transform s = a != null ? a : b;
                    transform.SetPositionAndRotation(s.position, s.rotation);
                }
                return;
            }

            if (!IsServerInitialized)
            {
                float t = 1f - Mathf.Exp(-15f * Time.deltaTime);
                transform.SetPositionAndRotation(Vector3.Lerp(transform.position, _position.Value, t),
                    Quaternion.Slerp(transform.rotation, _rotation.Value, t));
            }
        }

        private void Refresh()
        {
            bool lifted = IsLifted;
            foreach (Collider c in _colliders)
            {
                if (c != null)
                    c.enabled = !lifted; // carried items don't bump the carrier or block aiming
            }
            if (IsServerInitialized && _body != null)
                _body.isKinematic = lifted;
            if (label != null)
            {
                label.text = LabelText();
                label.gameObject.SetActive(!lifted); // a carried item's label would fill the carrier's view
            }
            StateChanged?.Invoke();
        }

        private string LabelText()
        {
            if (definition == null)
                return name;
            var flags = new List<string>();
            if (definition.Has(ItemFlags.Contraband)) flags.Add("CONTRABAND");
            if (definition.Has(ItemFlags.Smelly)) flags.Add("SMELLY");
            if (definition.Has(ItemFlags.Heavy)) flags.Add("HEAVY (2)");
            string title = _homeTeam.Value != Match.TeamId.None
                ? $"{Match.TeamManager.NameOf(_homeTeam.Value)}'s {definition.DisplayName}"
                : definition.DisplayName;
            return flags.Count == 0 ? title : $"{title}\n{string.Join(" · ", flags)}";
        }
    }
}
