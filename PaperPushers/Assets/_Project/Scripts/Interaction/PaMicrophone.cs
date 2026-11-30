using FishNet.Object;
using PaperPushers.AI;
using PaperPushers.Voice;
using UnityEngine;

namespace PaperPushers.Interaction
{
    /// <summary>
    /// The reception PA (PLAN P5.3): hold E and everyone in the office hears your voice at full volume. It's loud —
    /// the Boss hears it too.
    /// </summary>
    public class PaMicrophone : NetworkBehaviour, IInteractable
    {
        [SerializeField, Range(0f, 1f)] private float noiseLoudness = 0.5f;
        [SerializeField] private float noiseInterval = 2f;

        private float _noiseTimer;

        public InteractionKind Kind => InteractionKind.Hold;
        public bool CanInteract(Interactor who) => true;
        public string GetPrompt(Interactor who) => "Talk on the PA (everyone hears you)";

        public bool TryGetProgress(Interactor who, out float progress01)
        {
            progress01 = 0f;
            return false;
        }

        public void ServerInteract(Interactor who) { }

        public void ServerHoldBegin(Interactor who)
        {
            who.GetComponent<VoiceChat>()?.ServerSetPa(true);
            _noiseTimer = 0f;
            Debug.Log($"[Voice] Client {who.OwnerId} is on the PA");
        }

        public void ServerHoldTick(Interactor who, float deltaTime)
        {
            _noiseTimer += deltaTime;
            if (_noiseTimer >= noiseInterval)
            {
                _noiseTimer -= noiseInterval;
                NoiseSystem.Emit(transform.position, noiseLoudness, NoiseType.Chatter, who.OwnerId);
            }
        }

        public void ServerHoldEnd(Interactor who)
        {
            who.GetComponent<VoiceChat>()?.ServerSetPa(false);
        }
    }
}
