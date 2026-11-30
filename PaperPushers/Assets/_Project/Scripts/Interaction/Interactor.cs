using System;
using System.Collections.Generic;
using FishNet.Object;
using PaperPushers.Player;
using UnityEngine;

namespace PaperPushers.Interaction
{
    /// <summary>
    /// On every player. The owner looks for an <see cref="IInteractable"/> in front of the head, exposes it for
    /// the HUD, and sends E presses/holds to the host as requests. The host validates reach, line of sight and
    /// CanInteract — on every tick for holds — before calling the interactable (ARCHITECTURE.md §6.3).
    /// </summary>
    public class Interactor : NetworkBehaviour
    {
        [Tooltip("Head / camera pivot. Aiming and reach are measured from here.")]
        [SerializeField] private Transform eye;

        /// <summary>The local player's interactor (null until our player spawns).</summary>
        public static Interactor Local { get; private set; }

        /// <summary>Owner only: what we're looking at and could use (null if nothing).</summary>
        public IInteractable Focus { get; private set; }

        /// <summary>Owner only: true while E is held on a Hold interactable.</summary>
        public bool IsHolding { get; private set; }

        /// <summary>Owner only: raised when <see cref="Focus"/> or <see cref="IsHolding"/> changes.</summary>
        public event Action StateChanged;

        /// <summary>All clients: this player just used something (host accepted a Press). Animation listens.</summary>
        public event Action Interacted;

        public Transform Eye => eye != null ? eye : transform;

        // Host-side hold state.
        private IInteractable _serverHold;

        private readonly RaycastHit[] _hitBuffer = new RaycastHit[16];

        // ------------------------------------------------------------------ lifecycle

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
            SetFocus(null);
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            ServerEndHold();
        }

        private void Update()
        {
            if (IsServerInitialized)
                ServerTickHold(Time.deltaTime);
            if (IsOwner)
                OwnerUpdate();
        }

        // ------------------------------------------------------------------ owner

        /// <summary>Frozen by the Boss or Looking Busy: hands off everything (P4.3/P4.4).</summary>
        public bool Restrained
        {
            get
            {
                var discipline = GetComponent<PlayerDiscipline>();
                var busy = GetComponent<LookBusy>();
                return (discipline != null && discipline.Locked) || (busy != null && (busy.Active || busy.Holding)) ||
                       Appearance.DrawingScreen.IsOpen;
            }
        }

        private void OwnerUpdate()
        {
            IInteractable target = Restrained ? null : FindFocus();
            if (!ReferenceEquals(target, Focus))
            {
                if (IsHolding)
                    StopHolding();
                SetFocus(target);
            }

            if (Focus == null)
                return;

            if (Focus.Kind == InteractionKind.Press)
            {
                if (PlayerInputReader.InteractPressed && Focus.CanInteract(this))
                    RpcRequestInteract(Focus.NetworkObject);
                return;
            }

            bool wantHold = PlayerInputReader.InteractHeld && Focus.CanInteract(this);
            if (wantHold && !IsHolding)
            {
                IsHolding = true;
                RpcBeginHold(Focus.NetworkObject);
                StateChanged?.Invoke();
            }
            else if (!wantHold && IsHolding)
            {
                StopHolding();
            }
        }

        /// <summary>Owner: let go of E now (Arcade's "alt-tab" into Look Busy, P7.1).</summary>
        public void CancelHold()
        {
            if (IsHolding)
                StopHolding();
        }

        private void StopHolding()
        {
            IsHolding = false;
            RpcEndHold();
            StateChanged?.Invoke();
        }

        private void SetFocus(IInteractable target)
        {
            if (ReferenceEquals(target, Focus))
                return;
            Focus = target;
            StateChanged?.Invoke();
        }

        private IInteractable FindFocus()
        {
            Transform e = Eye;
            if (!Physics.Raycast(e.position, e.forward, out RaycastHit hit, InteractionRules.Reach, ~0, QueryTriggerInteraction.Ignore))
                return null;
            if (hit.collider.transform.IsChildOf(transform))
                return null;
            IInteractable target = hit.collider.GetComponentInParent<IInteractable>();
            return target != null && target.NetworkObject != null && target.NetworkObject.IsSpawned ? target : null;
        }

        /// <summary>Owner only: 0–1 progress to show in the HUD ring (0 if not holding).</summary>
        public float HoldProgress
        {
            get
            {
                if (!IsHolding || Focus == null)
                    return 0f;
                return Focus.TryGetProgress(this, out float p) ? Mathf.Clamp01(p) : 0f;
            }
        }

        // ------------------------------------------------------------------ requests

        [ServerRpc]
        private void RpcRequestInteract(NetworkObject target) => ServerTryInteract(target);

        [ServerRpc]
        private void RpcBeginHold(NetworkObject target) => ServerBeginHold(target);

        [ServerRpc]
        private void RpcEndHold() => ServerEndHold();

        // ------------------------------------------------------------------ host

        /// <summary>Host: validate and perform a Press interaction. Public for tests.</summary>
        public bool ServerTryInteract(NetworkObject target)
        {
            if (!ServerValidate(target, out IInteractable interactable, out string reason))
            {
                Debug.Log($"[Interact] Rejected request from client {OwnerId}: {reason}");
                return false;
            }
            if (interactable.Kind != InteractionKind.Press)
                return false;
            interactable.ServerInteract(this);
            RpcInteracted();
            return true;
        }

        [ObserversRpc]
        private void RpcInteracted() => Interacted?.Invoke();

        /// <summary>Host: start a Hold interaction (ended automatically when it stops being valid).</summary>
        public bool ServerBeginHold(NetworkObject target)
        {
            ServerEndHold();
            if (!ServerValidate(target, out IInteractable interactable, out string reason))
            {
                Debug.Log($"[Interact] Rejected hold from client {OwnerId}: {reason}");
                return false;
            }
            if (interactable.Kind != InteractionKind.Hold)
                return false;
            _serverHold = interactable;
            interactable.ServerHoldBegin(this);
            return true;
        }

        public void ServerEndHold()
        {
            if (_serverHold == null)
                return;
            IInteractable ended = _serverHold;
            _serverHold = null;
            if (ended as UnityEngine.Object != null) // may have been destroyed
                ended.ServerHoldEnd(this);
        }

        /// <summary>Host: what this player is currently holding E on (null if nothing).</summary>
        public IInteractable ServerHoldTarget => _serverHold;

        private void ServerTickHold(float dt)
        {
            if (_serverHold == null)
                return;
            if (!ServerValidate(_serverHold.NetworkObject, out _, out string reason))
            {
                Debug.Log($"[Interact] Hold by client {OwnerId} interrupted: {reason}");
                ServerEndHold();
                return;
            }
            _serverHold.ServerHoldTick(this, dt);
        }

        private bool ServerValidate(NetworkObject target, out IInteractable interactable, out string reason)
        {
            interactable = null;
            if (target == null || !target.IsSpawned)
            {
                reason = "no such object";
                return false;
            }
            interactable = target.GetComponent<IInteractable>();
            if (interactable == null)
            {
                reason = $"{target.name} isn't interactable";
                return false;
            }
            var discipline = GetComponent<PlayerDiscipline>();
            var busy = GetComponent<LookBusy>();
            if ((discipline != null && discipline.Locked) || (busy != null && busy.Active))
            {
                reason = discipline != null && discipline.Locked ? "frozen by the Boss" : "looking busy";
                return false;
            }

            Vector3 eyePos = Eye.position;
            Vector3 point = ClosestPoint(target, eyePos);
            float distance = Vector3.Distance(eyePos, point);
            if (!InteractionRules.WithinReach(eyePos, point, InteractionRules.Reach + InteractionRules.HostSlack))
            {
                reason = $"{target.name} out of reach ({distance:F1} m)";
                return false;
            }
            if (!HasLineOfSight(eyePos, point, distance, target.transform))
            {
                reason = $"{target.name} not in line of sight";
                return false;
            }
            if (!interactable.CanInteract(this))
            {
                reason = $"{target.name} can't be used right now";
                return false;
            }
            reason = null;
            return true;
        }

        private static Vector3 ClosestPoint(NetworkObject target, Vector3 from)
        {
            Vector3 best = target.transform.position;
            float bestSqr = float.MaxValue;
            foreach (Collider c in target.GetComponentsInChildren<Collider>())
            {
                if (!c.enabled || c.isTrigger)
                    continue;
                Vector3 p = c.ClosestPoint(from);
                float d = (p - from).sqrMagnitude;
                if (d < bestSqr)
                {
                    bestSqr = d;
                    best = p;
                }
            }
            return best;
        }

        private bool HasLineOfSight(Vector3 from, Vector3 to, float distance, Transform target)
        {
            if (distance < 0.01f)
                return true;
            Vector3 dir = (to - from) / distance;
            int count = Physics.RaycastNonAlloc(from, dir, _hitBuffer, distance, ~0, QueryTriggerInteraction.Collide);
            var hits = new List<InteractionRules.Hit>(count);
            for (int i = 0; i < count; i++)
            {
                Transform t = _hitBuffer[i].collider.transform;
                bool ignore = t.IsChildOf(target) || t.IsChildOf(transform);
                hits.Add(new InteractionRules.Hit(_hitBuffer[i].distance, ignore, _hitBuffer[i].collider.isTrigger));
            }
            return InteractionRules.LineOfSightClear(hits, distance);
        }
    }
}
