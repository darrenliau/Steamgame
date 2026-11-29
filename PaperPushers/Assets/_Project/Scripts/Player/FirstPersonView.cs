using UnityEngine;

namespace PaperPushers.Player
{
    /// <summary>
    /// First-person body for the local player (PLAN P7.3b):
    /// • <b>Full-body awareness</b> — your real body stays visible; only the head bone is collapsed (on your
    ///   screen only) and the camera follows your eyes, so looking down shows your legs and torso.
    /// • <b>Viewmodel arms</b> (Counter-Strike style) — an arms-only copy of your body on the FirstPersonArms
    ///   layer, drawn by an overlay camera so hands never clip into walls. It mirrors your Animator's
    ///   triggers/poses and holds a raised "ready" pose so hands are always in view; walking, pressing and
    ///   celebrating move it procedurally (bob / poke / bounce), like CS viewmodels.
    /// Remote players are unaffected (they see your whole character).
    /// </summary>
    [DefaultExecutionOrder(-100)] // before NetworkItem places carried items at our hand socket
    public class FirstPersonView : MonoBehaviour
    {
        public const string ArmsLayerName = "FirstPersonArms";
        private const string ShowHandsPref = "pp.showHands";
        private const string FovPref = "pp.fov";
        private const string BobPref = "pp.viewBob";

        [SerializeField] private PlayerController controller;
        [SerializeField] private CharacterAppearance appearance;
        [SerializeField] private CharacterAnimator characterAnimator;
        [Tooltip("Overlay camera (child of the player camera) that draws only the FirstPersonArms layer + HUD.")]
        [SerializeField] private Camera viewmodelCamera;
        [Tooltip("Child of the player camera holding the arms-only bodies (one per body variant).")]
        [SerializeField] private GameObject viewmodelRoot;
        [SerializeField] private GameObject[] viewmodelBodies = new GameObject[0];
        [SerializeField] private Renderer[] viewmodelRenderers = new Renderer[0];
        [Tooltip("Where carried items sit for their carrier (moved between the viewmodel's hands every frame).")]
        [SerializeField] private Transform viewmodelHandSocket;
        [Tooltip("Eye position relative to the head bone, in the body's space (up, forward).")]
        [SerializeField] private Vector3 eyeOffset = new Vector3(0f, 0.06f, 0.11f);
        [SerializeField] private float eyeFollow = 30f;
        [Tooltip("How raised the viewmodel arms are when not carrying anything (0 = hanging, 1 = carry pose). " +
                 "Below ~0.9 the hands drop out of view.")]
        [SerializeField, Range(0f, 1f)] private float readyArms = 1f;
        [Tooltip("Where the viewmodel's head sits relative to the camera (right, up, forward). With this default the " +
                 "hands sit ~30–42 cm ahead in the lower third of the view (tuned from measured hand positions).")]
        [SerializeField] private Vector3 viewmodelOffset = new Vector3(-0.06f, 0.23f, 0.08f);
        [SerializeField, Range(40f, 90f)] private float viewmodelFov = 60f;
        [Tooltip("Pitch of the viewmodel (negative tilts the arms up into view).")]
        [SerializeField, Range(-40f, 40f)] private float viewmodelTilt;
        public float ViewmodelTilt { get => viewmodelTilt; set => viewmodelTilt = value; }

        /// <summary>Tuning (tests try variants): viewmodel placement, how raised idle arms are, overlay FOV.</summary>
        public Vector3 ViewmodelOffset { get => viewmodelOffset; set => viewmodelOffset = value; }
        public float ReadyArms { get => readyArms; set => readyArms = Mathf.Clamp01(value); }
        public float ViewmodelFov { get => viewmodelFov; set => viewmodelFov = value; }

        /// <summary>The local player's first-person view (null until our player spawns).</summary>
        public static FirstPersonView Local { get; private set; }

        /// <summary>Player setting: show the viewmodel hands.</summary>
        public static bool ShowHands
        {
            get => PlayerPrefs.GetInt(ShowHandsPref, 1) == 1;
            set => PlayerPrefs.SetInt(ShowHandsPref, value ? 1 : 0);
        }

        /// <summary>Player setting: viewmodel walk bob (0 = off / reduce motion, 1 = full).</summary>
        public static float BobIntensity
        {
            get => Mathf.Clamp01(PlayerPrefs.GetFloat(BobPref, 1f));
            set => PlayerPrefs.SetFloat(BobPref, Mathf.Clamp01(value));
        }

        /// <summary>Player setting: world field of view (60–100).</summary>
        public static float FieldOfView
        {
            get => Mathf.Clamp(PlayerPrefs.GetFloat(FovPref, 75f), 60f, 100f);
            set => PlayerPrefs.SetFloat(FovPref, Mathf.Clamp(value, 60f, 100f));
        }

        /// <summary>The overlay camera when hands are showing (HUD draws through it so hands don't cover it).</summary>
        public static Camera ActiveOverlay => Local != null && Local.ViewmodelActive ? Local.viewmodelCamera : null;

        public bool ViewmodelActive { get; private set; }
        public bool HeadHidden { get; private set; }
        public Transform HeadBone => _head;
        public Transform ViewmodelHandSocket => viewmodelHandSocket;
        public Camera ViewmodelCamera => viewmodelCamera;
        /// <summary>0–1: how far the hands are pushed forward by a press/point gesture right now.</summary>
        public float GesturePoke { get; private set; }
        /// <summary>Current procedural walk-bob offset of the hands (camera space).</summary>
        public Vector3 Bob { get; private set; }

        private float _bobPhase, _bobWeight;
        private int _gesture;
        private float _gestureStart = -10f;

        private void OnEnable()
        {
            if (characterAnimator != null)
                characterAnimator.Triggered += OnGesture;
        }

        private void OnGesture(int id)
        {
            _gesture = id;
            _gestureStart = Time.time;
        }

        private Transform _head;
        private Vector3 _headScale = Vector3.one;
        private int _resolvedBody = -2;
        private Vector3 _defaultPivot;
        private bool _pivotInitialised;
        private Animator _viewAnim;
        private Transform _viewHandL, _viewHandR;
        private MaterialPropertyBlock _block;

        private void Awake()
        {
            if (viewmodelRoot != null)
                viewmodelRoot.SetActive(false);
            if (viewmodelCamera != null)
                viewmodelCamera.enabled = false;
        }

        private void OnDisable()
        {
            if (characterAnimator != null)
                characterAnimator.Triggered -= OnGesture;
            RestoreHead();
            if (Local == this)
                Local = null;
        }

        private void LateUpdate()
        {
            if (controller == null)
                return;
            if (!_pivotInitialised && controller.CameraPivot != null)
            {
                _defaultPivot = controller.CameraPivot.localPosition;
                _pivotInitialised = true;
            }

            if (!controller.IsOwner)
            {
                RestoreHead();
                SetViewmodel(false);
                return;
            }
            Local = this;
            ResolveBody();

            controller.PlayerCamera.fieldOfView = FieldOfView;
            bool firstPerson = !controller.IsThirdPerson;

            if (firstPerson && _head != null)
            {
                // Collapse the head (and hair/eyes, which hang off it) so it doesn't fill the view.
                _head.localScale = _headScale * 0.001f;
                HeadHidden = true;

                // Camera at the eyes: follows head bob, crouch, nap…
                Transform body = controller.transform;
                Vector3 target = _head.position + body.rotation * eyeOffset;
                Transform pivot = controller.CameraPivot;
                float t = 1f - Mathf.Exp(-eyeFollow * Time.deltaTime);
                pivot.position = Vector3.Lerp(pivot.position, target, t);
            }
            else
            {
                RestoreHead();
                controller.CameraPivot.localPosition = _defaultPivot;
            }

            PoseType pose = GetComponent<PlayerPose>() != null ? GetComponent<PlayerPose>().Pose : PoseType.Normal;
            bool armsFit = pose == PoseType.Normal || pose == PoseType.Working || pose == PoseType.LookingBusy;
            SetViewmodel(firstPerson && ShowHands && armsFit);
            if (ViewmodelActive)
                UpdateViewmodel();
        }

        private void ResolveBody()
        {
            int index = appearance != null ? appearance.ActiveBody : 0;
            if (index == _resolvedBody && _head != null)
                return;
            RestoreHead();
            _resolvedBody = index;

            CharacterAppearance.BodyVariant variant = appearance != null ? appearance.ActiveVariant : null;
            _head = variant != null && variant.root != null ? FindDeep(variant.root.transform, "Head") : null;
            if (_head != null)
                _headScale = _head.localScale.sqrMagnitude > 0.0001f ? _head.localScale : Vector3.one;

            // Viewmodel copy matching the body (male/female).
            int vm = Mathf.Clamp(index < 0 ? 0 : index, 0, Mathf.Max(0, viewmodelBodies.Length - 1));
            for (int i = 0; i < viewmodelBodies.Length; i++)
            {
                if (viewmodelBodies[i] != null)
                    viewmodelBodies[i].SetActive(i == vm);
            }
            _viewAnim = viewmodelBodies.Length > 0 && viewmodelBodies[vm] != null ? viewmodelBodies[vm].GetComponent<Animator>() : null;
            _viewHandL = _viewAnim != null ? FindDeep(_viewAnim.transform, "hand_l") : null;
            _viewHandR = _viewAnim != null ? FindDeep(_viewAnim.transform, "hand_r") : null;
            characterAnimator?.SetMirror(_viewAnim, readyArms);
        }

        private void UpdateViewmodel()
        {
            // CS-style motion: the arms hold still in the ready pose; walking bobs them, a press/point
            // pokes them forward, celebrating bounces them up (the body's own clips would leave the view).
            float dt = Time.deltaTime;
            float speed = characterAnimator != null ? characterAnimator.Speed : 0f;
            float moving = Mathf.Clamp01(speed / 6.5f);
            _bobWeight = Mathf.Lerp(_bobWeight, speed > 0.3f ? 0.4f + 0.6f * moving : 0f, 1f - Mathf.Exp(-8f * dt));
            _bobPhase += dt * (6f + 6f * moving);
            Bob = new Vector3(Mathf.Sin(_bobPhase) * 0.012f, -Mathf.Abs(Mathf.Cos(_bobPhase)) * 0.016f, 0f) * (_bobWeight * BobIntensity);

            // Driven by the gesture trigger (not the Animator state) so a repeat press pokes again.
            float poke = 0f, cheer = 0f;
            float seconds = Time.time - _gestureStart;
            if (_gesture == CharacterAnimator.InteractId || _gesture == CharacterAnimator.PointId)
                poke = Mathf.Sin(Mathf.Clamp01(seconds / 0.5f) * Mathf.PI);              // out and back in half a second
            else if (_gesture == CharacterAnimator.CelebrateId && seconds < 2f)
                cheer = Mathf.Abs(Mathf.Sin(seconds * Mathf.PI * 2.5f)) * (1f - seconds / 2f); // fist-pump bounce
            GesturePoke = poke;
            Vector3 gesture = new Vector3(0f, -0.01f * poke + 0.05f * cheer, 0.07f * poke);

            if (viewmodelRoot != null)
                viewmodelRoot.transform.SetLocalPositionAndRotation(viewmodelOffset + Bob + gesture,
                    Quaternion.Euler(viewmodelTilt, 0f, 0f));
            if (viewmodelCamera != null)
                viewmodelCamera.fieldOfView = viewmodelFov;
            characterAnimator?.SetMirror(_viewAnim, readyArms);

            // Same shirt colour / skin as the real body.
            CharacterAppearance.BodyVariant variant = appearance != null ? appearance.ActiveVariant : null;
            int vm = Mathf.Clamp(_resolvedBody < 0 ? 0 : _resolvedBody, 0, Mathf.Max(0, viewmodelRenderers.Length - 1));
            if (variant != null && variant.body != null && viewmodelRenderers.Length > 0 && viewmodelRenderers[vm] != null)
            {
                _block ??= new MaterialPropertyBlock();
                variant.body.GetPropertyBlock(_block);
                viewmodelRenderers[vm].SetPropertyBlock(_block);
            }

            // Carried items sit between the viewmodel's hands.
            if (viewmodelHandSocket != null && _viewHandL != null && _viewHandR != null)
            {
                Vector3 mid = (_viewHandL.position + _viewHandR.position) * 0.5f;
                Transform cam = controller.PlayerCamera.transform;
                viewmodelHandSocket.SetPositionAndRotation(mid + cam.forward * 0.06f, Quaternion.LookRotation(cam.forward, Vector3.up));
            }
        }

        private void SetViewmodel(bool active)
        {
            if (ViewmodelActive == active && viewmodelRoot != null && viewmodelRoot.activeSelf == active)
                return;
            ViewmodelActive = active;
            if (viewmodelRoot != null)
                viewmodelRoot.SetActive(active);
            if (viewmodelCamera != null)
            {
                viewmodelCamera.enabled = active;
                viewmodelCamera.fieldOfView = viewmodelFov;
            }
        }

        private void RestoreHead()
        {
            if (_head != null && HeadHidden)
                _head.localScale = _headScale;
            HeadHidden = false;
        }

        private static Transform FindDeep(Transform root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == name)
                    return t;
            }
            return null;
        }
    }
}
