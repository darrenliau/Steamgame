using UnityEngine;

namespace PaperPushers.Player
{
    /// <summary>
    /// A short shake of your camera (PLAN P7.3: being caught). Rotates the camera a little each frame and settles back;
    /// runs after the controller so it doesn't fight the third-person camera.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class CameraShake : MonoBehaviour
    {
        private static CameraShake _local;
        private float _until;
        private float _duration = 1f;
        private float _degrees;

        /// <summary>Is the local camera shaking right now (tests)?</summary>
        public static bool Active => _local != null && Time.time < _local._until;

        private void OnEnable() => _local = this; // only the owner's camera is ever enabled

        private void OnDisable()
        {
            if (_local == this)
                _local = null;
            transform.localRotation = Quaternion.identity;
        }

        public static void Shake(float seconds, float degrees)
        {
            if (_local == null)
                return;
            _local._duration = Mathf.Max(0.01f, seconds);
            _local._until = Time.time + seconds;
            _local._degrees = degrees;
        }

        private void LateUpdate()
        {
            float left = _until - Time.time;
            if (left <= 0f)
            {
                if (transform.localRotation != Quaternion.identity)
                    transform.localRotation = Quaternion.identity;
                return;
            }
            float strength = _degrees * (left / _duration);
            transform.localRotation = Quaternion.Euler(Random.Range(-strength, strength), Random.Range(-strength, strength), Random.Range(-strength, strength) * 0.5f);
        }
    }
}
