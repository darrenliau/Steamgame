using FishNet.Object;
using UnityEngine;

namespace PaperPushers.Interaction
{
    public enum InteractionKind
    {
        /// <summary>One press of E.</summary>
        Press,
        /// <summary>Hold E; the host ticks the interactable every frame while you keep holding (and stay valid).</summary>
        Hold,
    }

    /// <summary>
    /// Anything a player can use with E (ARCHITECTURE.md §6.3). Implemented by NetworkBehaviours so the
    /// client can name the target in a ServerRpc. Clients only *request*; the host validates via
    /// <see cref="Interactor"/> and then calls the Server* methods.
    /// </summary>
    public interface IInteractable
    {
        NetworkObject NetworkObject { get; }
        Transform transform { get; }

        InteractionKind Kind { get; }

        /// <summary>Runs on clients (prompt) and on the host (validation) — base it on synced state only.</summary>
        bool CanInteract(Interactor who);

        /// <summary>Short verb phrase for the HUD, e.g. "Power Nap" → "Hold [E] Power Nap".</summary>
        string GetPrompt(Interactor who);

        /// <summary>Progress 0–1 for the HUD ring while holding. Return false if there's nothing to show.</summary>
        bool TryGetProgress(Interactor who, out float progress01);

        // ---- Host only
        void ServerInteract(Interactor who);
        void ServerHoldBegin(Interactor who);
        void ServerHoldTick(Interactor who, float deltaTime);
        void ServerHoldEnd(Interactor who);
    }
}
