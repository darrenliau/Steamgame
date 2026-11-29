using System;
using PaperPushers.Player;
using UnityEngine;

namespace PaperPushers.AI
{
    /// <summary>
    /// TEMPORARY until the networked BossAI (PLAN P4.1): a non-networked Boss that walks a fixed route and
    /// stops to lecture or point, so his look and animations can be seen now. Every client runs the same
    /// clock-driven routine, so they roughly agree — but nothing here is authoritative or collidable.
    /// </summary>
    public class BossStandIn : MonoBehaviour
    {
        public enum StopAction { Idle, Talk, Point }

        [Serializable]
        public struct Stop
        {
            public Vector3 position;
            public StopAction action;
            public float seconds;
        }

        [SerializeField] private Stop[] route = Array.Empty<Stop>();
        [SerializeField] private float walkSpeed = 1.4f;
        [SerializeField] private float turnDegreesPerSecond = 240f;
        [SerializeField] private CharacterAnimator characterAnimator;
        [SerializeField] private CharacterAppearance appearance;
        [SerializeField] private Color suit = new Color(0.16f, 0.17f, 0.21f);

        private int _target;

        private void Awake()
        {
            // Dark suit (jacket + trousers), grey slicked hair; the red tie is part of his model.
            if (appearance != null)
                appearance.ApplyExact(bodyIndex: 0, hairIndex: 0, darkSkin: false, shirt: suit, trousersColour: suit);
        }
        private float _waitUntil = -1f;
        private bool _arrived;

        /// <summary>What he's doing now (for tests).</summary>
        public string Activity { get; private set; } = "Starting";

        private void Start()
        {
            if (route.Length > 0)
                transform.position = route[0].position;
        }

        private void Update()
        {
            if (route.Length < 2 || characterAnimator == null)
                return;

            Stop stop = route[_target];
            if (_arrived)
            {
                if (Time.time < _waitUntil)
                    return;
                characterAnimator.SetPose(PoseType.Normal);
                _arrived = false;
                _target = (_target + 1) % route.Length;
                stop = route[_target];
            }

            Vector3 to = stop.position - transform.position;
            to.y = 0f;
            float distance = to.magnitude;
            if (distance > 0.05f)
            {
                Activity = "Patrolling";
                Quaternion face = Quaternion.LookRotation(to / distance, Vector3.up);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, face, turnDegreesPerSecond * Time.deltaTime);
                transform.position += to / distance * Mathf.Min(distance, walkSpeed * Time.deltaTime);
                return;
            }

            // Arrived: do this stop's action.
            _arrived = true;
            _waitUntil = Time.time + stop.seconds;
            switch (stop.action)
            {
                case StopAction.Talk:
                    Activity = "Lecturing";
                    characterAnimator.SetPose(PoseType.Talking);
                    break;
                case StopAction.Point:
                    Activity = "Pointing";
                    characterAnimator.PlayPoint();
                    break;
                default:
                    Activity = "Idle";
                    break;
            }
        }
    }
}
