using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using InputKey = UnityEngine.InputSystem.Key;
#endif

namespace PaperPushers.Player
{
    /// <summary>
    /// Replaces the player's movement input — used by test bots (Diagnostics.AutoPilot).
    /// Menu keys (Esc, F1, mouse clicks) still come from the real devices.
    /// </summary>
    public interface IPlayerInputSource
    {
        Vector2 Move { get; }
        /// <summary>Mouse-equivalent look delta for this frame, in pixels.</summary>
        Vector2 LookDelta { get; }
        bool Sprint { get; }
        bool JumpPressed { get; }
        bool ToggleViewPressed { get; }
        bool InteractHeld { get; }
        bool InteractPressed { get; }
        bool DropPressed { get; }
        /// <summary>Hold F at a desk: Look Busy (P4.4).</summary>
        bool LookBusyHeld { get; }
        /// <summary>Push-to-talk held (P5.1).</summary>
        bool TalkHeld { get; }
    }

    /// <summary>
    /// Reads raw keyboard/mouse input for the local player.
    /// Works with the new Input System package or the legacy Input Manager,
    /// whichever the project has enabled (Project Settings → Player → Active Input Handling).
    /// </summary>
    public static class PlayerInputReader
    {
#if !ENABLE_INPUT_SYSTEM
        // Legacy "Mouse X/Y" axes are pixel delta × 0.1 by default; scale back to pixels
        // so the same sensitivity value feels the same with either backend.
        private const float LegacyMouseScale = 10f;
#endif

        /// <summary>When set, movement/look/jump/sprint/view come from here instead of the devices.</summary>
        public static IPlayerInputSource Override { get; set; }

        /// <summary>WASD as a vector (x = strafe, y = forward), length ≤ 1.</summary>
        public static Vector2 Move
        {
            get
            {
                if (Override != null)
                    return Vector2.ClampMagnitude(Override.Move, 1f);
                Vector2 v = Vector2.zero;
                if (IsHeld(KeyCode.W)) v.y += 1f;
                if (IsHeld(KeyCode.S)) v.y -= 1f;
                if (IsHeld(KeyCode.D)) v.x += 1f;
                if (IsHeld(KeyCode.A)) v.x -= 1f;
                return Vector2.ClampMagnitude(v, 1f);
            }
        }

        /// <summary>Mouse movement this frame, in pixels.</summary>
        public static Vector2 LookDelta
        {
            get
            {
                if (Override != null)
                    return Override.LookDelta;
#if ENABLE_INPUT_SYSTEM
                return Mouse.current != null ? Mouse.current.delta.ReadValue() : Vector2.zero;
#else
                return new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * LegacyMouseScale;
#endif
            }
        }

        /// <summary>Mouse position in screen pixels (origin bottom-left, like Input.mousePosition).</summary>
        public static Vector2 MousePosition
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                return Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;
#else
                return Input.mousePosition;
#endif
            }
        }

        public static bool Sprint => Override != null ? Override.Sprint : IsHeld(KeyCode.LeftShift);
        public static bool JumpPressed => Override != null ? Override.JumpPressed : WasPressed(KeyCode.Space);
        public static bool ToggleViewPressed => Override != null ? Override.ToggleViewPressed : WasPressed(KeyCode.V);
        public static bool InteractHeld => Override != null ? Override.InteractHeld : IsHeld(KeyCode.E);
        public static bool InteractPressed => Override != null ? Override.InteractPressed : WasPressed(KeyCode.E);
        public static bool DropPressed => Override != null ? Override.DropPressed : WasPressed(KeyCode.Q);
        public static bool LookBusyHeld => Override != null ? Override.LookBusyHeld : IsHeld(KeyCode.F);
        /// <summary>Push-to-talk (key from <see cref="Voice.VoiceSettings.PushToTalkKey"/>, default T).</summary>
        public static bool TalkHeld => (Override != null && Override.TalkHeld) || IsHeld(Voice.VoiceSettings.PushToTalkKey);
        public static bool TalkPressed => WasPressed(Voice.VoiceSettings.PushToTalkKey);
        public static bool EscapePressed => WasPressed(KeyCode.Escape);
        public static bool ToggleMenuPressed => WasPressed(KeyCode.F1);

        public static bool PrimaryClickPressed
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                return Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
#else
                return Input.GetMouseButtonDown(0);
#endif
            }
        }

        private static bool IsHeld(KeyCode key)
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            InputKey k = ToKey(key);
            return kb != null && k != InputKey.None && kb[k].isPressed;
#else
            return Input.GetKey(key);
#endif
        }

        private static bool WasPressed(KeyCode key)
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard kb = Keyboard.current;
            InputKey k = ToKey(key);
            return kb != null && k != InputKey.None && kb[k].wasPressedThisFrame;
#else
            return Input.GetKeyDown(key);
#endif
        }

#if ENABLE_INPUT_SYSTEM
        private static InputKey ToKey(KeyCode code)
        {
            switch (code)
            {
                case KeyCode.W: return InputKey.W;
                case KeyCode.A: return InputKey.A;
                case KeyCode.S: return InputKey.S;
                case KeyCode.D: return InputKey.D;
                case KeyCode.V: return InputKey.V;
                case KeyCode.E: return InputKey.E;
                case KeyCode.Q: return InputKey.Q;
                case KeyCode.F: return InputKey.F;
                case KeyCode.T: return InputKey.T;
                case KeyCode.B: return InputKey.B;
                case KeyCode.G: return InputKey.G;
                case KeyCode.CapsLock: return InputKey.CapsLock;
                case KeyCode.Space: return InputKey.Space;
                case KeyCode.LeftShift: return InputKey.LeftShift;
                case KeyCode.Escape: return InputKey.Escape;
                case KeyCode.F1: return InputKey.F1;
                default:
                    Debug.LogError($"[PlayerInputReader] No Input System mapping for {code}");
                    return InputKey.None;
            }
        }
#endif
    }
}
