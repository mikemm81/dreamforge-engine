// SPDX-License-Identifier: GPL-3.0-only
using UnityEngine;
using UnityEngine.InputSystem;

namespace DreamForge.Player
{
    /// <summary>
    /// First-person movement for walking a level. Keyboard: W/S or up/down forward and back, A/D or the
    /// left/right arrows strafe, keypad 7/9 turn (arrows strafing and keypad 9 turning are OBSERVED in the
    /// original), Shift to run; the keypad mirrors the play screen's arrow pad (7 turn left, 8 forward,
    /// 9 turn right, 4/6 turn around, 1/3 strafe, 2 back). Other code (the mouse zones) can
    /// drive it through <see cref="ExternalMove"/> and <see cref="ExternalTurn"/>. Mouse look (click to lock the
    /// cursor, Esc to release) is a developer option, off by default. Gravity, no jumping.
    /// NOT FROM DATA: the keys; the original's key bindings aren't known.
    /// Uses the Input System directly; the project has the old Input Manager turned off.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class FirstPersonController : MonoBehaviour
    {
        [SerializeField] float moveSpeed = 4f;
        [SerializeField] float runMultiplier = 2f;
        [Tooltip("Degrees per pixel of mouse movement.")]
        [SerializeField] float lookSensitivity = 0.12f;
        [SerializeField] float gravity = -20f;
        [Tooltip("Degrees per second when turning with the keys or the mouse zones.")]
        [SerializeField] float turnSpeed = 90f;

        /// <summary>Developer option: lock the cursor on click and look with the mouse (off: the cursor stays visible).</summary>
        public bool MouseLook { get; set; }
        /// <summary>Set by other code each frame: x strafe right, y forward (-1..1). Cleared after use.</summary>
        public Vector2 ExternalMove { get; set; }
        /// <summary>Set by other code each frame: turn right (+) or left (-), -1..1. Cleared after use.</summary>
        public float ExternalTurn { get; set; }
        /// <summary>Speed multiplier for <see cref="ExternalMove"/>.</summary>
        public float ExternalMoveScale { get; set; } = 1f;
        public float MoveSpeed { get => moveSpeed; set => moveSpeed = value; }
        public float TurnSpeed { get => turnSpeed; set => turnSpeed = value; }

        /// <summary>Turns on the spot by <paramref name="degrees"/> (clockwise seen from above).</summary>
        public void TurnBy(float degrees) => transform.Rotate(0, degrees, 0, Space.World);

        public Camera Eye { get; private set; }
        /// <summary>When false, input is ignored (for example while the top-down camera is showing).</summary>
        public bool InputEnabled { get; set; } = true;
        /// <summary>The controller touched a collider during a move (walls, doors, floor).</summary>
        public event System.Action<ControllerColliderHit> Hit;
        /// <summary>After every move, keyboard-driven or from <see cref="Move"/>.</summary>
        public event System.Action Moved;

        CharacterController cc;
        float pitch, verticalSpeed;

        /// <summary>Sizes the capsule and puts the eye camera at <paramref name="eyeHeight"/> above the feet.</summary>
        public void Configure(float height, float radius, float eyeHeight)
        {
            cc = GetComponent<CharacterController>();
            cc.height = height;
            cc.radius = radius;
            cc.center = new Vector3(0, height / 2f, 0);   // transform sits at the feet
            cc.stepOffset = Mathf.Min(0.3f, height * 0.25f);
            cc.skinWidth = Mathf.Max(0.01f, radius * 0.1f);

            if (Eye == null)
            {
                var go = new GameObject("Eye");
                go.transform.SetParent(transform, false);
                Eye = go.AddComponent<Camera>();
                Eye.tag = "MainCamera";
                Eye.nearClipPlane = 0.05f;
                go.AddComponent<AudioListener>();
            }
            Eye.transform.localPosition = new Vector3(0, eyeHeight, 0);
        }

        /// <summary>Moves the feet to <paramref name="feet"/> without the controller resisting the jump.</summary>
        public void Teleport(Vector3 feet, float yawDegrees)
        {
            cc.enabled = false;
            transform.SetPositionAndRotation(feet, Quaternion.Euler(0, yawDegrees, 0));
            cc.enabled = true;
            verticalSpeed = 0;
        }

        void Update()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;

            if (InputEnabled && MouseLook && mouse != null && mouse.leftButton.wasPressedThisFrame)
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }

            if (!MouseLook && Cursor.lockState == CursorLockMode.Locked)
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
            if (InputEnabled && MouseLook && Cursor.lockState == CursorLockMode.Locked && mouse != null)
            {
                Vector2 d = mouse.delta.ReadValue() * lookSensitivity;
                transform.Rotate(0, d.x, 0, Space.World);
                pitch = Mathf.Clamp(pitch - d.y, -85f, 85f);
                if (Eye != null) Eye.transform.localRotation = Quaternion.Euler(pitch, 0, 0);
            }

            Vector2 input = Vector2.zero;
            float turn = 0;
            if (InputEnabled && kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed || kb.numpad8Key.isPressed) input.y += 1;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed || kb.numpad2Key.isPressed) input.y -= 1;
                // OBSERVED in the original (DOSBox): the left/right arrows strafe and keypad 7/9 turn
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed || kb.numpad3Key.isPressed) input.x += 1;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed || kb.numpad1Key.isPressed) input.x -= 1;
                if (kb.numpad9Key.isPressed) turn += 1;
                if (kb.numpad7Key.isPressed) turn -= 1;
                if (kb.numpad4Key.wasPressedThisFrame) TurnBy(-180f);
                if (kb.numpad6Key.wasPressedThisFrame) TurnBy(180f);
            }
            float scale = 1f;
            if (InputEnabled && (ExternalMove != Vector2.zero || ExternalTurn != 0))
            {
                if (input == Vector2.zero) { input = ExternalMove; scale = ExternalMoveScale; }
                if (turn == 0) turn = ExternalTurn;
            }
            ExternalMove = Vector2.zero;
            ExternalTurn = 0;
            if (turn != 0) TurnBy(Mathf.Clamp(turn, -1f, 1f) * turnSpeed * Time.deltaTime);
            Vector3 move = transform.right * input.x + transform.forward * input.y;
            if (move.sqrMagnitude > 1) move.Normalize();
            float speed = moveSpeed * scale * (kb != null && kb.leftShiftKey.isPressed ? runMultiplier : 1f);

            verticalSpeed = cc.isGrounded ? -1f : verticalSpeed + gravity * Time.deltaTime;
            Move((move * speed + Vector3.up * verticalSpeed) * Time.deltaTime);
        }

        /// <summary>Moves with collision, exactly as walking does (also used to drive the player from code).</summary>
        public void Move(Vector3 delta)
        {
            cc.Move(delta);
            Moved?.Invoke();
        }

        void OnControllerColliderHit(ControllerColliderHit h) => Hit?.Invoke(h);
    }
}
