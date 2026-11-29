using FishNet.Object;
using PaperPushers.AI;
using PaperPushers.Match;
using UnityEngine;

namespace PaperPushers.Interaction
{
    /// <summary>
    /// Pull the Boss away (PLAN P4.5; GDD §5.2 "Distract"): the fire alarm, or ringing his phone. He walks to
    /// <see cref="destination"/>, stays there a while and doesn't watch anyone. Shared cooldown; only during the shift.
    /// </summary>
    public class BossDistractor : NetworkBehaviour, IInteractable
    {
        [SerializeField] private string verb = "Pull the Fire Alarm";
        [SerializeField] private string announcement = "FIRE ALARM! The Boss goes to check it out.";
        [Tooltip("Where the Boss goes (and stays).")]
        [SerializeField] private Transform destination;
        [SerializeField] private float seconds = 12f;

        public InteractionKind Kind => InteractionKind.Press;

        public bool CanInteract(Interactor who)
        {
            BossAI boss = BossAI.Instance;
            return InShift() && boss != null && boss.DistractReady && boss.State != BossState.Lecture && destination != null;
        }

        public string GetPrompt(Interactor who)
        {
            BossAI boss = BossAI.Instance;
            if (!InShift())
                return $"{verb} (during the shift)";
            if (boss != null && !boss.DistractReady)
                return $"{verb} (ready in {Mathf.CeilToInt(boss.DistractSecondsLeft)} s)";
            return verb;
        }

        public bool TryGetProgress(Interactor who, out float progress01)
        {
            progress01 = 0f;
            return false;
        }

        public void ServerInteract(Interactor who)
        {
            if (BossAI.Instance != null && destination != null && BossAI.Instance.ServerDistract(destination.position, seconds, announcement))
                Debug.Log($"[Boss] Client {who.OwnerId}: {verb}");
        }

        public void ServerHoldBegin(Interactor who) { }
        public void ServerHoldTick(Interactor who, float deltaTime) { }
        public void ServerHoldEnd(Interactor who) { }

        private static bool InShift() => MatchController.Instance != null && MatchController.Instance.Phase == MatchPhase.Shift;
    }
}
