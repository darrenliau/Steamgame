using FishNet.Object;
using PaperPushers.AI;
using PaperPushers.Match;
using PaperPushers.Player;
using UnityEngine;

namespace PaperPushers.Interaction
{
    /// <summary>
    /// Office phone (PLAN P4.5; GDD §5.2 "Snitch"): tip off the Boss about the other team. If one of them is slacking
    /// right now he hurries over to the nearest one; if nobody is, it's a false tip and YOUR team gets the warning.
    /// Long per-team cooldown. Only during the shift.
    /// </summary>
    public class SnitchPhone : NetworkBehaviour, IInteractable
    {
        public InteractionKind Kind => InteractionKind.Press;

        public bool CanInteract(Interactor who)
        {
            if (!InShift() || PenaltySystem.Instance == null || BossAI.Instance == null)
                return false;
            return PenaltySystem.Instance.SnitchReady(TeamOf(who));
        }

        public string GetPrompt(Interactor who)
        {
            if (!InShift())
                return "Office phone (snitching opens at 09:00)";
            PenaltySystem penalties = PenaltySystem.Instance;
            TeamId team = TeamOf(who);
            if (penalties != null && !penalties.SnitchReady(team))
                return $"Snitch to the Boss (ready in {Mathf.CeilToInt(penalties.SnitchSecondsLeft(team))} s)";
            return "Snitch on the other team";
        }

        public bool TryGetProgress(Interactor who, out float progress01)
        {
            progress01 = 0f;
            return false;
        }

        public void ServerInteract(Interactor who)
        {
            PenaltySystem penalties = PenaltySystem.Instance;
            BossAI boss = BossAI.Instance;
            if (penalties == null || boss == null || !InShift())
                return;
            TeamId team = TeamOf(who);
            penalties.ServerStartSnitchCooldown(team);

            // Nearest rival who's slacking right now (the Boss goes where the snitch says).
            TeamId rival = TeamRules.Other(team);
            PlayerController best = null;
            float bestDistance = float.MaxValue;
            foreach (PlayerController p in FindObjectsByType<PlayerController>())
            {
                if (p == null || !p.IsSpawned || TeamManager.Instance == null || TeamManager.Instance.TeamOf(p.OwnerId) != rival)
                    continue;
                if (!BossPerception.Evaluate(p).Suspicious)
                    continue;
                float d = Vector3.Distance(p.transform.position, boss.transform.position);
                if (d < bestDistance)
                {
                    best = p;
                    bestDistance = d;
                }
            }

            PlayerController snitch = who.GetComponent<PlayerController>();
            if (best == null)
            {
                penalties.ServerFalseTip(snitch);
                return;
            }
            Debug.Log($"[Boss] {TeamManager.NameOf(team)} snitched on client {best.OwnerId}");
            MatchController.Instance?.GetComponent<AwardTracker>()?.ServerRecordSnitch(who.OwnerId);
            boss.ServerTip(best.transform.position);
            boss.ServerAnnounce($"Someone from {TeamManager.NameOf(team)} snitched! The Boss is on his way...");
        }

        public void ServerHoldBegin(Interactor who) { }
        public void ServerHoldTick(Interactor who, float deltaTime) { }
        public void ServerHoldEnd(Interactor who) { }

        private static bool InShift() => MatchController.Instance != null && MatchController.Instance.Phase == MatchPhase.Shift;

        private static TeamId TeamOf(Interactor who) =>
            TeamManager.Instance != null && who != null ? TeamManager.Instance.TeamOf(who.OwnerId) : TeamId.None;
    }
}
