using System;
using FishNet.Object;
using UnityEngine;

namespace PaperPushers.AI
{
    /// <summary>
    /// ARCHITECTURE §6.5: noises happen on the host (snoring, the copier flash, the microwave ding…); this relays each one
    /// to every client so they can play its sound (PLAN P7.3). Smells are silent (you see the cloud). Lives on the Match.
    /// </summary>
    public class NoiseBroadcaster : NetworkBehaviour
    {
        /// <summary>Every client: a noise happened (type, where, how loud 0–1).</summary>
        public static event Action<NoiseType, Vector3, float> Heard;

        public override void OnStartServer()
        {
            base.OnStartServer();
            NoiseSystem.NoiseEmitted += OnNoise;
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            NoiseSystem.NoiseEmitted -= OnNoise;
        }

        private void OnNoise(NoiseEvent e)
        {
            if (e.Type == NoiseType.Smell)
                return;
            RpcNoise(e.Type, e.Position, e.Loudness);
        }

        [ObserversRpc]
        private void RpcNoise(NoiseType type, Vector3 position, float loudness) => Heard?.Invoke(type, position, loudness);
    }
}
