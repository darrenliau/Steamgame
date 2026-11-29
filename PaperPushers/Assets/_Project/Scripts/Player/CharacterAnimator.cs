using PaperPushers.Interaction;
using UnityEngine;

namespace PaperPushers.Player
{
    /// <summary>
    /// Drives a humanoid Animator from what the character is doing — on every client, for every character
    /// (local and remote players, the Boss). Speed and grounded are derived from the transform's movement,
    /// so remote characters animate correctly from NetworkTransform alone; the pose comes from the synced
    /// <see cref="PlayerPose"/>; one-shot actions (press, celebrate) come from events.
    /// </summary>
    public class CharacterAnimator : MonoBehaviour
    {
        public static readonly int SpeedId = Animator.StringToHash("Speed");
        public static readonly int GroundedId = Animator.StringToHash("Grounded");
        public static readonly int PoseId = Animator.StringToHash("Pose");
        public static readonly int InteractId = Animator.StringToHash("Interact");
        public static readonly int CelebrateId = Animator.StringToHash("Celebrate");
        public static readonly int PointId = Animator.StringToHash("Point");

        [Tooltip("Leave empty to use the first active Animator under this object.")]
        [SerializeField] private Animator animator;
        [SerializeField] private float speedSmoothing = 12f;
        [Tooltip("Seconds without ground under the feet before we count as airborne (stairs, small steps).")]
        [SerializeField] private float coyoteTime = 0.15f;

        private PlayerPose _pose;
        private Interactor _interactor;
        private CarrySystem _carry;
        private Vector3 _lastPosition;
        private float _speed;
        private float _lastGroundedTime;
        private PoseType _poseOverride = PoseType.Normal;
        private bool _hasPoseOverride;

        /// <summary>Smoothed horizontal speed (m/s) currently fed to the Animator.</summary>
        public float Speed => _speed;
        public bool Grounded { get; private set; } = true;
        /// <summary>Weight of the carry (arms-out) layer, 0–1.</summary>
        public float CarryWeight { get; private set; }
        public Animator Animator => ResolveAnimator();

        private void Awake()
        {
            _pose = GetComponentInParent<PlayerPose>();
            _interactor = GetComponentInParent<Interactor>();
            _carry = GetComponentInParent<CarrySystem>();
            _lastPosition = transform.position;
            _lastGroundedTime = Time.time;
        }

        private void OnEnable()
        {
            if (_interactor != null)
                _interactor.Interacted += OnInteracted;
            Tasks.TaskStation.Celebrated += OnCelebrated;
        }

        private void OnDisable()
        {
            if (_interactor != null)
                _interactor.Interacted -= OnInteracted;
            Tasks.TaskStation.Celebrated -= OnCelebrated;
        }

        /// <summary>For characters without a synced PlayerPose (e.g. the Boss): set the pose directly.</summary>
        public void SetPose(PoseType pose)
        {
            _poseOverride = pose;
            _hasPoseOverride = true;
        }

        private static readonly string[] KnownStates =
            { "Locomotion", "Airborne", "Land", "Nap", "Working", "Kneeling", "Sitting", "Talking", "Interact", "Celebrate", "Point" };

        /// <summary>Name of the Animator state being played (diagnostics: bots, tests).</summary>
        public string CurrentStateName()
        {
            Animator anim = ResolveAnimator();
            if (anim == null)
                return "none";
            AnimatorStateInfo info = anim.GetCurrentAnimatorStateInfo(0);
            foreach (string s in KnownStates)
            {
                if (info.IsName(s))
                    return s;
            }
            return "unknown";
        }

        public void PlayInteract() => Trigger(InteractId);
        public void PlayCelebrate() => Trigger(CelebrateId);
        public void PlayPoint() => Trigger(PointId);

        // ---- Mirrors: extra Animators that copy this one (the first-person viewmodel arms).
        private Animator _mirror;
        private float _mirrorMinCarry;

        /// <summary>Copy every parameter/trigger to another Animator (the owner's viewmodel arms).
        /// <paramref name="minCarryWeight"/> keeps its arms raised into view even when not carrying.</summary>
        public void SetMirror(Animator mirror, float minCarryWeight)
        {
            _mirror = mirror;
            _mirrorMinCarry = minCarryWeight;
        }

        public Animator Mirror => _mirror;

        /// <summary>A one-off gesture was triggered (<see cref="InteractId"/>, <see cref="CelebrateId"/>, <see cref="PointId"/>).</summary>
        public event System.Action<int> Triggered;

        private void Trigger(int id)
        {
            // Not forwarded to the mirror: full-body gesture clips bend the viewmodel's spine and swing its
            // shoulders into the lens. FirstPersonView animates gestures procedurally from this event instead.
            Triggered?.Invoke(id);
            ResolveAnimator()?.SetTrigger(id);
        }

        private void Update()
        {
            Animator anim = ResolveAnimator();
            float dt = Time.deltaTime;
            Vector3 position = transform.position;
            if (dt > 0f)
            {
                Vector3 delta = position - _lastPosition;
                float horizontal = new Vector2(delta.x, delta.z).magnitude / dt;
                if (horizontal > 15f) // teleport / respawn: not a run
                    horizontal = 0f;
                _speed = Mathf.Lerp(_speed, horizontal, 1f - Mathf.Exp(-speedSmoothing * dt));
                if (_speed < 0.05f)
                    _speed = 0f;
            }
            _lastPosition = position;

            if (Physics.Raycast(position + Vector3.up * 0.1f, Vector3.down, 0.3f, ~0, QueryTriggerInteraction.Ignore))
                _lastGroundedTime = Time.time;
            Grounded = Time.time - _lastGroundedTime <= coyoteTime;

            if (anim == null)
                return;
            anim.SetFloat(SpeedId, _speed);
            anim.SetBool(GroundedId, Grounded);
            PoseType pose = _hasPoseOverride ? _poseOverride : (_pose != null ? _pose.Pose : PoseType.Normal);
            anim.SetInteger(PoseId, (int)pose);

            // Upper-body "carry" layer (arms out in front) while actually carrying something.
            float target = _carry != null && _carry.IsCarrying ? 1f : 0f;
            CarryWeight = Mathf.MoveTowards(CarryWeight, target, 5f * dt);
            if (anim.layerCount > 1)
                anim.SetLayerWeight(1, CarryWeight);

            if (_mirror != null && _mirror.isActiveAndEnabled)
            {
                // Speed stays 0: a full-body run cycle leans/bobs the torso and swings the shoulders into the
                // lens. The viewmodel stands still and FirstPersonView adds a procedural walk bob instead.
                _mirror.SetFloat(SpeedId, 0f);
                _mirror.SetBool(GroundedId, Grounded);
                _mirror.SetInteger(PoseId, (int)pose);
                if (_mirror.layerCount > 1)
                    _mirror.SetLayerWeight(1, Mathf.Max(CarryWeight, _mirrorMinCarry));
            }
        }

        private void OnInteracted() => PlayInteract();

        private void OnCelebrated(GameObject who)
        {
            if (who != null && transform.IsChildOf(who.transform))
                PlayCelebrate();
        }

        private Animator ResolveAnimator()
        {
            if (animator != null && animator.isActiveAndEnabled)
                return animator;
            foreach (Animator a in GetComponentsInChildren<Animator>())
            {
                if (a.isActiveAndEnabled)
                {
                    animator = a;
                    return a;
                }
            }
            return null;
        }
    }
}
