using PaperPushers.AI;
using PaperPushers.Match;
using PaperPushers.Player;
using PaperPushers.Tasks;
using UnityEngine;

namespace PaperPushers.Audio
{
    /// <summary>
    /// Juice (PLAN P7.3): turns game events into sound and particles on every client — snoring, the copier, the
    /// microwave ding and office chatter (relayed noises), a chime when a task is done, the Boss's whistle when he
    /// spots you, a sting + camera shake when you're caught, a bell at 09:00 and a fanfare + confetti at 17:00.
    /// Listens to gameplay events only.
    /// </summary>
    public class GameFeedback : MonoBehaviour
    {
        [SerializeField] private GameObject confettiPrefab;

        private BossAI _boss;
        private MatchController _match;

        /// <summary>Confetti bursts so far (tests).</summary>
        public static int ConfettiBursts { get; private set; }

        private void OnEnable()
        {
            NoiseBroadcaster.Heard += OnNoise;
            TaskStation.Celebrated += OnCelebrated;
            PenaltySystem.Caught += OnCaught;
        }

        private void OnDisable()
        {
            NoiseBroadcaster.Heard -= OnNoise;
            TaskStation.Celebrated -= OnCelebrated;
            PenaltySystem.Caught -= OnCaught;
        }

        private MatchPhase _lastPhase = MatchPhase.Lobby;
        private BossState _lastBossState = BossState.Idle;

        private void Update()
        {
            // Watch the synced state each frame (scene singletons come and go with the network, so polling is
            // simpler and can't miss a change the way a stale event subscription can).
            _match = MatchController.Instance;
            bool connected = FishNet.InstanceFinder.IsClientStarted;
            MatchPhase phase = _match != null && connected ? _match.Phase : MatchPhase.Lobby;
            if (phase != _lastPhase)
            {
                _lastPhase = phase;
                OnPhase(phase);
            }
            _boss = BossAI.Instance;
            BossState state = _boss != null && connected ? _boss.State : BossState.Idle;
            if (state != _lastBossState)
            {
                _lastBossState = state;
                OnBossState(state);
            }
        }

        private static void OnNoise(NoiseType type, Vector3 position, float loudness)
        {
            float volume = Mathf.Clamp01(0.35f + loudness);
            switch (type)
            {
                case NoiseType.Snore: Sfx.PlayAt(SfxId.Snore, position, volume, 18f); break;
                case NoiseType.Ding: Sfx.PlayAt(SfxId.MicrowaveDing, position, volume, 25f); break;
                case NoiseType.Flash: Sfx.PlayAt(SfxId.Copier, position, volume, 20f); break;
                case NoiseType.Chatter: Sfx.PlayAt(SfxId.Chatter, position, volume * 0.7f, 14f); break;
                case NoiseType.Crash: Sfx.PlayAt(SfxId.Footstep, position, 1f, 25f); break;
            }
        }

        private static void OnCelebrated(GameObject who)
        {
            if (who != null)
                Sfx.PlayAt(SfxId.TaskComplete, who.transform.position + Vector3.up * 1.5f, 0.9f, 15f);
        }

        private void OnBossState(BossState state)
        {
            if (state == BossState.Confront && _boss != null)
                Sfx.PlayAt(SfxId.BossWhistle, _boss.transform.position + Vector3.up * 1.6f, 1f, 35f);
        }

        private static void OnCaught(CatchReport report)
        {
            bool me = FishNet.InstanceFinder.ClientManager != null && FishNet.InstanceFinder.ClientManager.Connection != null &&
                      FishNet.InstanceFinder.ClientManager.Connection.ClientId == report.ClientId;
            Sfx.Play2D(SfxId.Caught, me ? 1f : 0.45f);
            if (me)
                CameraShake.Shake(0.6f, 2.5f);
        }

        private void OnPhase(MatchPhase phase)
        {
            if (phase == MatchPhase.Shift)
                Sfx.Play2D(SfxId.ShiftBell, 0.8f);
            else if (phase == MatchPhase.Results)
            {
                Sfx.Play2D(SfxId.Fanfare, 0.9f);
                BurstConfetti();
            }
        }

        /// <summary>Confetti in front of your camera.</summary>
        public void BurstConfetti()
        {
            Camera cam = Camera.main;
            if (confettiPrefab == null || cam == null)
                return;
            Transform t = cam.transform;
            GameObject c = Instantiate(confettiPrefab, t.position + t.forward * 2.2f - t.up * 0.8f, Quaternion.LookRotation(Vector3.up));
            Destroy(c, 6f);
            ConfettiBursts++;
        }
    }
}
