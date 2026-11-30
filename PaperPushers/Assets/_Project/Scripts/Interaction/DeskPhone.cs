using FishNet.Object;
using FishNet.Object.Synchronizing;
using PaperPushers.Voice;
using UnityEngine;

namespace PaperPushers.Interaction
{
    /// <summary>
    /// A desk phone on a line (PLAN P5.3): hold E to pick up. When someone picks up the phone at the other end of the
    /// same line, the two of you hear each other in your ear wherever you are (2D, full volume).
    /// </summary>
    public class DeskPhone : NetworkBehaviour, IInteractable
    {
        [SerializeField] private int line = 1;
        [Tooltip("Where the other phone on this line is, for the prompt (\"the break room\").")]
        [SerializeField] private string otherEnd = "the other phone";

        private readonly SyncVar<int> _holder = new SyncVar<int>(-1);

        public int LineNumber => line;
        /// <summary>Client id holding this handset (-1 = on the hook).</summary>
        public int Holder => _holder.Value;

        /// <summary>Both phones on this line are picked up.</summary>
        public bool Connected
        {
            get
            {
                if (_holder.Value < 0)
                    return false;
                foreach (DeskPhone p in FindObjectsByType<DeskPhone>())
                {
                    if (p != this && p.line == line && p.Holder >= 0 && p.Holder != _holder.Value)
                        return true;
                }
                return false;
            }
        }

        public InteractionKind Kind => InteractionKind.Hold;
        public bool CanInteract(Interactor who) => _holder.Value < 0 || _holder.Value == who.OwnerId;

        public string GetPrompt(Interactor who)
        {
            if (_holder.Value >= 0 && _holder.Value != who.OwnerId)
                return "Phone (in use)";
            return $"Call {otherEnd}";
        }

        public bool TryGetProgress(Interactor who, out float progress01)
        {
            progress01 = 0f;
            return false;
        }

        public void ServerInteract(Interactor who) { }

        public void ServerHoldBegin(Interactor who)
        {
            _holder.Value = who.OwnerId;
            who.GetComponent<VoiceChat>()?.ServerSetLine(line);
            Debug.Log($"[Voice] Client {who.OwnerId} picked up a phone on line {line}" + (Connected ? " — connected" : string.Empty));
        }

        public void ServerHoldTick(Interactor who, float deltaTime) { }

        public void ServerHoldEnd(Interactor who)
        {
            if (_holder.Value == who.OwnerId)
                _holder.Value = -1;
            who.GetComponent<VoiceChat>()?.ServerSetLine(0);
        }
    }
}
