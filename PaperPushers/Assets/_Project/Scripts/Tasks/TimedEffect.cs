using FishNet.Object;
using UnityEngine;

namespace PaperPushers.Tasks
{
    /// <summary>
    /// A task's completion effect that lasts a while and then removes itself (PLAN P7.1): the photocopier's flash, a
    /// desk covered in sticky notes. Spawned by the host where the task finished; every client sees it. An optional
    /// light flashes at the start; an optional noise tells the Boss.
    /// </summary>
    public class TimedEffect : NetworkBehaviour
    {
        [SerializeField] private float lifetime = 2f;
        [Tooltip("Flashes from full brightness to off over flashSeconds.")]
        [SerializeField] private Light flash;
        [SerializeField] private float flashSeconds = 0.4f;
        [SerializeField] private AI.NoiseType noiseType = AI.NoiseType.Flash;
        [SerializeField, Range(0f, 1f)] private float noiseLoudness;

        private float _born;
        private float _flashIntensity;

        private void Awake()
        {
            _born = Time.time;
            if (flash != null)
                _flashIntensity = flash.intensity;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            if (noiseLoudness > 0f)
                AI.NoiseSystem.Emit(transform.position, noiseLoudness, noiseType, -1);
        }

        private void Update()
        {
            float age = Time.time - _born;
            if (flash != null)
                flash.intensity = _flashIntensity * Mathf.Clamp01(1f - age / Mathf.Max(0.01f, flashSeconds));
            if (IsServerInitialized && age >= lifetime)
                Despawn();
        }
    }
}
