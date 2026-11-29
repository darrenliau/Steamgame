using System;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;

namespace PaperPushers.Player
{
    /// <summary>
    /// A player's standing with the Boss (PLAN P4.3): warnings this shift, being lectured (frozen), the HR meeting
    /// (teleported to the Boss's office and frozen), and a short immunity afterwards. Host writes; everyone sees.
    /// </summary>
    public class PlayerDiscipline : NetworkBehaviour
    {
        private readonly SyncVar<int> _warnings = new SyncVar<int>(0);
        private readonly SyncVar<float> _lockLeft = new SyncVar<float>(0f);
        private readonly SyncVar<bool> _inHr = new SyncVar<bool>(false);

        // Host only.
        private float _serverLock;
        private float _immuneUntil;

        public int Warnings => _warnings.Value;
        /// <summary>Frozen (being lectured or in the HR meeting): no moving, no tasks.</summary>
        public bool Locked => _lockLeft.Value > 0f;
        public bool InHr => _inHr.Value;
        public float LockSecondsLeft => _lockLeft.Value;
        /// <summary>Host: just lectured / back from HR — the Boss leaves them alone for a moment.</summary>
        public bool ServerImmune => Time.time < _immuneUntil || _serverLock > 0f;

        /// <summary>Every client: warnings / lock / HR changed (UI listens).</summary>
        public event Action Changed;

        private void Awake()
        {
            _warnings.OnChange += (_, __, ___) => Changed?.Invoke();
            _lockLeft.OnChange += (_, __, ___) => Changed?.Invoke();
            _inHr.OnChange += (_, __, ___) => Changed?.Invoke();
        }

        // ------------------------------------------------------------------ host

        public int ServerAddWarning()
        {
            _warnings.Value++;
            return _warnings.Value;
        }

        public void ServerResetWarnings()
        {
            _warnings.Value = 0;
            _serverLock = 0f;
            _immuneUntil = 0f;
            _lockLeft.Value = 0f;
            _inHr.Value = false;
        }

        /// <summary>Freeze for <paramref name="seconds"/> (keeps a longer lock already running), then a short immunity.</summary>
        public void ServerLock(float seconds, float immunityAfter)
        {
            _serverLock = Mathf.Max(_serverLock, seconds);
            _immuneUntil = Mathf.Max(_immuneUntil, Time.time + _serverLock + immunityAfter);
            _lockLeft.Value = _serverLock;
        }

        /// <summary>"SEE ME IN MY OFFICE": teleport to the HR spot, freeze, warnings back to zero.</summary>
        public void ServerSendToHr(Vector3 position, float yaw, float seconds, float immunityAfter)
        {
            _warnings.Value = 0;
            _inHr.Value = true;
            ServerLock(seconds, immunityAfter);
            if (Owner != null && Owner.IsValid)
                RpcTeleport(Owner, position, yaw);
        }

        private void Update()
        {
            if (!IsServerInitialized || _serverLock <= 0f)
                return;
            _serverLock = Mathf.Max(0f, _serverLock - Time.deltaTime);
            // ~4 updates a second is plenty for a countdown.
            if (_serverLock <= 0f || Mathf.Abs(_lockLeft.Value - _serverLock) >= 0.25f)
                _lockLeft.Value = _serverLock;
            if (_serverLock <= 0f && _inHr.Value)
            {
                _inHr.Value = false;
                Debug.Log($"[Boss] Client {OwnerId} is back from HR");
            }
        }

        // ------------------------------------------------------------------ owner

        /// <summary>Movement is client-authoritative, so the owner moves themselves into the HR meeting.</summary>
        [TargetRpc]
        private void RpcTeleport(NetworkConnection conn, Vector3 position, float yaw)
        {
            var cc = GetComponent<CharacterController>();
            if (cc != null)
                cc.enabled = false;
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            if (cc != null)
                cc.enabled = true;
        }
    }
}
