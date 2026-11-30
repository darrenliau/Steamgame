using FishNet.Object;
using UnityEngine;
using UnityEngine.Rendering;

namespace PaperPushers.Player
{
    /// <summary>
    /// First/third-person movement for the local (owning) player.
    /// Movement is client-authoritative (ARCHITECTURE.md §4.2): the owner moves itself and
    /// FishNet's NetworkTransform (Client Authoritative) syncs the result to everyone else.
    ///
    /// Controls: WASD move · Shift sprint · Space jump · Mouse look · V toggle 1st/3rd person ·
    /// Esc free cursor (click to re-capture).
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : NetworkBehaviour
    {
        [Header("Movement")]
        [SerializeField] private float walkSpeed = 4f;
        [SerializeField] private float sprintSpeed = 6.5f;
        [SerializeField] private float jumpHeight = 1.0f;
        [SerializeField] private float gravity = -20f;

        [Header("Camera")]
        [Tooltip("Empty child at head height. Pitch (look up/down) rotates this.")]
        [SerializeField] private Transform cameraPivot;
        [Tooltip("Camera under cameraPivot. Disabled until we know we own this player.")]
        [SerializeField] private Camera playerCamera;
        [SerializeField] private Vector3 thirdPersonOffset = new Vector3(0.6f, 0.3f, -3f);

        [Header("Body")]
        [Tooltip("Renderers of this player's own body. Shadows-only in first person so they don't block the view.")]
        [SerializeField] private Renderer[] bodyRenderers = new Renderer[0];

        /// <summary>True when the cursor is captured and the player is steering with the mouse.</summary>
        /// <remarks>
        /// Tracked by us rather than read back from <see cref="Cursor.lockState"/>: the OS can't lock a cursor
        /// without a window (batch-mode tests), and Unity restores the lock itself when the window regains focus.
        /// </remarks>
        public static bool LocalCursorCaptured { get; private set; }

        private CharacterController _controller;
        private Interaction.CarrySystem _carry;
        private PlayerDiscipline _discipline;
        private LookBusy _lookBusy;
        private GameObject _sceneCamera;
        private float _verticalVelocity;
        private float _pitch;
        private bool _thirdPerson;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _carry = GetComponent<Interaction.CarrySystem>();
            _discipline = GetComponent<PlayerDiscipline>();
            _lookBusy = GetComponent<LookBusy>();
            // Every copy of the player starts with its camera off; only the owner enables theirs.
            if (playerCamera != null)
                playerCamera.gameObject.SetActive(false);
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            if (!IsOwner)
                return;

            // Swap the scene's overview camera for our own.
            Camera current = Camera.main;
            if (current != null && current != playerCamera)
            {
                _sceneCamera = current.gameObject;
                _sceneCamera.SetActive(false);
            }

            playerCamera.gameObject.SetActive(true);
            SetThirdPerson(false);
            SetCursorCaptured(true);
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
            if (!IsOwner)
                return;

            if (_sceneCamera != null)
                _sceneCamera.SetActive(true);
            SetCursorCaptured(false);
        }

        private void Update()
        {
            if (!IsOwner)
                return;

            HandleCursorAndView();
            HandleLook();
            HandleMovement();
        }

        private void LateUpdate()
        {
            if (IsOwner && _thirdPerson)
                KeepThirdPersonCameraOutOfWalls();
        }

        /// <summary>
        /// Pull the third-person camera in front of any wall between the head and its usual spot,
        /// so tight rooms (the supply closet) don't put the camera outside the room.
        /// </summary>
        private void KeepThirdPersonCameraOutOfWalls()
        {
            const float radius = 0.2f;
            const float margin = 0.05f;
            Vector3 origin = cameraPivot.position;
            Vector3 desired = cameraPivot.TransformPoint(thirdPersonOffset);
            Vector3 toCam = desired - origin;
            float distance = toCam.magnitude;
            if (distance < 0.001f)
                return;
            Vector3 dir = toCam / distance;

            float allowed = distance;
            int hits = Physics.SphereCastNonAlloc(origin, radius, dir, _camHits, distance, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits; i++)
            {
                if (_camHits[i].collider.transform.IsChildOf(transform))
                    continue; // our own body
                if (_camHits[i].distance < allowed)
                    allowed = Mathf.Max(0f, _camHits[i].distance - margin);
            }
            playerCamera.transform.position = origin + dir * allowed;
        }

        private readonly RaycastHit[] _camHits = new RaycastHit[8];

        private void HandleCursorAndView()
        {
            if (PlayerInputReader.EscapePressed)
                SetCursorCaptured(false);
            else if (PlayerInputReader.PrimaryClickPressed && !LocalCursorCaptured && !DevUiHasMouse())
                SetCursorCaptured(true);

            if (PlayerInputReader.ToggleViewPressed)
                SetThirdPerson(!_thirdPerson);
        }

        private void HandleLook()
        {
            if (!LocalCursorCaptured)
                return;

            // Mouse delta is already per-frame: don't multiply by deltaTime.
            Vector2 look = PlayerInputReader.LookDelta * GameSettings.MouseSensitivity;
            transform.Rotate(0f, look.x, 0f);                 // yaw turns the whole body
            _pitch = Mathf.Clamp(_pitch - look.y, -80f, 80f); // pitch only tilts the camera
            cameraPivot.localRotation = Quaternion.Euler(_pitch, 0f, 0f);
        }

        private void HandleMovement()
        {
            // Movement keys still work with a free cursor so you can walk while a menu is open.
            // Frozen while lectured / in HR, or while Looking Busy (P4.3/P4.4).
            bool frozen = (_discipline != null && _discipline.Locked) || (_lookBusy != null && (_lookBusy.Holding || _lookBusy.Active)) ||
                          Appearance.DrawingScreen.IsOpen;
            Vector2 input = frozen ? Vector2.zero : PlayerInputReader.Move;
            Interaction.CarrySystem carry = _carry;
            bool sprint = PlayerInputReader.Sprint && (carry == null || carry.CanSprint);
            float speed = (sprint ? sprintSpeed : walkSpeed) * (carry != null ? carry.SpeedMultiplier : 1f);
            Vector3 move = (transform.right * input.x + transform.forward * input.y) * speed;

            if (_controller.isGrounded)
            {
                if (_verticalVelocity < 0f)
                    _verticalVelocity = -2f; // keeps the controller snapped to the ground
                if (PlayerInputReader.JumpPressed && !frozen)
                    _verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
            }

            _verticalVelocity += gravity * Time.deltaTime;
            move.y = _verticalVelocity;
            _controller.Move(move * Time.deltaTime);
        }

        /// <summary>Owner: true when the camera is behind the player (V).</summary>
        public bool IsThirdPerson => _thirdPerson;

        /// <summary>Owner: raised when switching first/third person.</summary>
        public event System.Action ViewChanged;

        public Camera PlayerCamera => playerCamera;
        public Transform CameraPivot => cameraPivot;

        private void SetThirdPerson(bool thirdPerson)
        {
            _thirdPerson = thirdPerson;
            playerCamera.transform.localPosition = thirdPerson ? thirdPersonOffset : Vector3.zero;

            // The body stays visible in first person too (you see your legs and torso when you look down);
            // FirstPersonView hides only the head for the owner. Without it, fall back to shadows-only.
            bool fullBody = thirdPerson || GetComponent<FirstPersonView>() != null;
            ShadowCastingMode mode = fullBody ? ShadowCastingMode.On : ShadowCastingMode.ShadowsOnly;
            foreach (Renderer r in bodyRenderers)
            {
                if (r != null)
                    r.shadowCastingMode = mode;
            }
            ViewChanged?.Invoke();
        }

        private static void SetCursorCaptured(bool captured)
        {
            LocalCursorCaptured = captured;
            Cursor.lockState = captured ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !captured;
        }

        /// <summary>Avoid re-capturing the cursor when the click was meant for the debug menu.</summary>
        private static bool DevUiHasMouse() =>
            PaperPushers.Networking.DevMenu.IsPointerOverMenu || Appearance.DrawingScreen.IsOpen || UI.MenuController.BlocksGame ||
            (UnityEngine.EventSystems.EventSystem.current != null && UnityEngine.EventSystems.EventSystem.current.IsPointerOverGameObject());

        /// <summary>A full-screen UI (the drawing screen) needs the mouse: free it. Clicking the game re-captures it.</summary>
        public static void ReleaseCursor() => SetCursorCaptured(false);

        /// <summary>Back to the game (Resume): capture the mouse again.</summary>
        public static void CaptureCursor() => SetCursorCaptured(true);
    }
}
