using FishNet.Object;
using UnityEngine;

namespace PaperPushers.AI
{
    /// <summary>
    /// A lingering smell (Microwave Fish, P2.3): emits Smell noise for the Boss (P4.2) for a while, then
    /// disappears. Spawned by the host as a task's completion effect; the cloud pulses on every client.
    /// </summary>
    public class StinkZone : NetworkBehaviour
    {
        [SerializeField] private float lifetime = 30f;
        [SerializeField] private float smellInterval = 3f;
        [SerializeField, Range(0f, 1f)] private float loudness = 0.5f;
        [SerializeField] private Transform cloud;

        private float _ends;
        private float _nextSmell;
        private Vector3 _cloudScale;

        public float Remaining => Mathf.Max(0f, _ends - Time.time);

        private void Awake()
        {
            if (cloud != null)
                _cloudScale = cloud.localScale;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            _ends = Time.time + lifetime;
            _nextSmell = Time.time;
            Debug.Log($"[Stink] Stink zone at {transform.position} for {lifetime:F0} s");
        }

        private void Update()
        {
            if (cloud != null)
            {
                float pulse = 1f + 0.08f * Mathf.Sin(Time.time * 2.5f);
                cloud.localScale = _cloudScale * pulse;
                cloud.Rotate(0f, 20f * Time.deltaTime, 0f);
            }

            if (!IsServerInitialized)
                return;
            if (Time.time >= _nextSmell)
            {
                _nextSmell = Time.time + smellInterval;
                NoiseSystem.Emit(transform.position, loudness, NoiseType.Smell, -1);
            }
            if (Time.time >= _ends)
                Despawn();
        }
    }
}
