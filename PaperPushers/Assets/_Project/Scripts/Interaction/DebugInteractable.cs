using System;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

namespace PaperPushers.Interaction
{
    /// <summary>
    /// The "Test Button" near spawn (P1.1): a Press interactable that counts uses and logs them on the host.
    /// </summary>
    public class DebugInteractable : NetworkBehaviour, IInteractable
    {
        [SerializeField] private string label = "Test Button";
        [SerializeField] private TextMesh counterText;

        private readonly SyncVar<int> _uses = new SyncVar<int>(0);

        public int Uses => _uses.Value;

        /// <summary>Raised on every client (and the host) when the count changes.</summary>
        public event Action<int> UsesChanged;

        public InteractionKind Kind => InteractionKind.Press;

        private void Awake() => _uses.OnChange += OnUsesChanged;
        private void OnDestroy() => _uses.OnChange -= OnUsesChanged;

        public override void OnStartClient()
        {
            base.OnStartClient();
            RefreshText();
        }

        public bool CanInteract(Interactor who) => true;
        public string GetPrompt(Interactor who) => $"Press {label}";

        public bool TryGetProgress(Interactor who, out float progress01)
        {
            progress01 = 0f;
            return false;
        }

        public void ServerInteract(Interactor who)
        {
            _uses.Value++;
            Debug.Log($"[Interact] {label} used by client {who.OwnerId} (total {_uses.Value})");
        }

        public void ServerHoldBegin(Interactor who) { }
        public void ServerHoldTick(Interactor who, float deltaTime) { }
        public void ServerHoldEnd(Interactor who) { }

        private void OnUsesChanged(int previous, int next, bool asServer)
        {
            RefreshText();
            UsesChanged?.Invoke(next);
        }

        private void RefreshText()
        {
            if (counterText != null)
                counterText.text = $"{label}\nused {_uses.Value}×";
        }
    }
}
