using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace ProjectAbyss.Rendering
{
    /// <summary>
    /// First-Person Stage Explorer & Sun Controller for Stage 1~3 environments.
    /// Controls:
    /// - WASD        : Move relative to look direction (Shift to sprint)
    /// - Space       : Jump (CharacterController with gravity & coyote time)
    /// - Mouse Move  : First-person look rotation (while cursor is locked)
    /// - Mouse Wheel : First-person FOV zoom in/out clamped to [minFov, maxFov]
    /// - ESC         : Toggle mouse cursor lock mode (Locked <-> Unlocked)
    /// - Q / E       : Rotate scene Directional Sun azimuth (Ctrl + Q/E for elevation)
    /// - H           : Toggle compact HUD overlay
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class PA_StageExplorerController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Camera targetCamera;
        [SerializeField] private Light sunLight;
        [SerializeField] private Transform visualProxy;

        [Header("Movement & Jump")]
        [SerializeField] private float moveSpeed = 5.5f;
        [SerializeField] private float sprintSpeed = 10.5f;
        [SerializeField] private float moveAccel = 14f;
        [SerializeField] private float jumpHeight = 1.45f;
        [SerializeField] private float gravity = -22f;
        [SerializeField] private float coyoteTime = 0.12f;

        [Header("First-Person Camera & FOV Zoom")]
        [SerializeField] private Vector3 eyeOffset = new Vector3(0f, 1.62f, 0f);
        [SerializeField] private float mouseSensitivity = 0.18f;
        [SerializeField] private float minPitch = -80f;
        [SerializeField] private float maxPitch = 85f;
        [SerializeField] private float defaultFov = 60f;
        [SerializeField] private float minFov = 20f;
        [SerializeField] private float maxFov = 85f;
        [SerializeField] private float zoomFovStep = 6.5f;
        [SerializeField] private float zoomSmooth = 12f;

        [Header("Sun Direction (Q / E)")]
        [SerializeField] private float sunYawSpeed = 48f;
        [SerializeField] private float sunPitchSpeed = 28f;
        [SerializeField] private float minSunPitch = 10f;
        [SerializeField] private float maxSunPitch = 85f;

        [Header("Cursor & HUD")]
        [SerializeField] private bool lockCursorOnStart = true;
        [SerializeField] private bool showHud = true;

        private CharacterController controller;
        private Vector3 horizontalVel;
        private float verticalVel;
        private float groundedTimer;

        private float yaw;
        private float pitch;
        private float targetFov;
        private float currentFov;
        private bool wantCursorLocked;
        private CursorLockMode prevLockState = CursorLockMode.None;

        private float sunPitch;
        private float sunYaw;

        private GUIStyle hudBoxStyle;
        private GUIStyle hudTextStyle;

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
            if (targetCamera == null) targetCamera = Camera.main;
            if (sunLight == null) sunLight = RenderSettings.sun;

            if (visualProxy != null)
                visualProxy.gameObject.SetActive(false);
        }

        private void Start()
        {
            yaw = transform.eulerAngles.y;
            pitch = 0f;

            float startFov = (targetCamera != null && defaultFov <= 0f) ? targetCamera.fieldOfView : defaultFov;
            targetFov = Mathf.Clamp(startFov, minFov, maxFov);
            currentFov = targetFov;

            if (sunLight == null) sunLight = RenderSettings.sun;
            if (sunLight != null)
            {
                Vector3 e = sunLight.transform.eulerAngles;
                sunPitch = NormalizeAngle(e.x);
                sunYaw = e.y;
            }

            SetCursorLock(lockCursorOnStart);
            UpdateFirstPersonCamera();
        }

        private void OnDisable()
        {
            if (Application.isPlaying)
                SetCursorLock(false);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            HandleCursorAndHudToggles();
            HandleSunRotation(dt);
            HandleCameraInput(dt);
            HandleMovementAndJump(dt);
        }

        private void LateUpdate()
        {
            UpdateFirstPersonCamera();
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (hasFocus && wantCursorLocked)
            {
                ApplyCursorState(true);
            }
        }

        private void HandleCursorAndHudToggles()
        {
            bool escPressed = WasEscapePressed();

            if (escPressed)
            {
                SetCursorLock(!wantCursorLocked);
            }
            else if (wantCursorLocked)
            {
                // Detect Unity Editor intercepting ESC to unlock cursor without forwarding the key event
                if (prevLockState == CursorLockMode.Locked && Cursor.lockState == CursorLockMode.None)
                {
                    SetCursorLock(false);
                }
                else if (Cursor.lockState != CursorLockMode.Locked)
                {
                    // Initial Play focus in Unity Editor: lock & hide as soon as Game View gets focus or click
                    if (WasLeftMousePressed())
                    {
                        ApplyCursorState(true);
                    }
                }
                else if (Cursor.visible)
                {
                    Cursor.visible = false;
                }
            }
            else
            {
                if (Cursor.lockState != CursorLockMode.None || !Cursor.visible)
                {
                    ApplyCursorState(false);
                }
            }

            prevLockState = Cursor.lockState;

            if (WasKeyPressedH())
            {
                showHud = !showHud;
            }
        }

        private void SetCursorLock(bool locked)
        {
            wantCursorLocked = locked;
            ApplyCursorState(locked);
        }

        private static void ApplyCursorState(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        private void HandleSunRotation(float dt)
        {
            if (sunLight == null)
            {
                sunLight = RenderSettings.sun;
                if (sunLight == null) return;
                Vector3 e = sunLight.transform.eulerAngles;
                sunPitch = NormalizeAngle(e.x);
                sunYaw = e.y;
            }

            float dir = 0f;
            if (IsKeyHeldQ()) dir -= 1f;
            if (IsKeyHeldE()) dir += 1f;

            if (Mathf.Abs(dir) > 0.01f)
            {
                if (IsCtrlHeld())
                {
                    sunPitch = Mathf.Clamp(sunPitch + dir * sunPitchSpeed * dt, minSunPitch, maxSunPitch);
                }
                else
                {
                    sunYaw = (sunYaw + dir * sunYawSpeed * dt + 360f) % 360f;
                }
                sunLight.transform.rotation = Quaternion.Euler(sunPitch, sunYaw, 0f);
            }
        }

        private void HandleCameraInput(float dt)
        {
            if (wantCursorLocked && Cursor.lockState == CursorLockMode.Locked)
            {
                Vector2 lookDelta = ReadMouseDelta();
                // Scale sensitivity slightly when zoomed in so fine inspection feels steady
                float fovScale = Mathf.Clamp(currentFov / Mathf.Max(1f, defaultFov), 0.35f, 1.25f);
                yaw += lookDelta.x * mouseSensitivity * fovScale;
                pitch = Mathf.Clamp(pitch - lookDelta.y * mouseSensitivity * fovScale, minPitch, maxPitch);
            }

            float scroll = ReadMouseScrollY();
            if (Mathf.Abs(scroll) > 0.0001f)
            {
                // Wheel up -> zoom in (smaller FOV), Wheel down -> zoom out (wider FOV)
                targetFov = Mathf.Clamp(targetFov - scroll * zoomFovStep, minFov, maxFov);
            }

            currentFov = Mathf.Lerp(currentFov, targetFov, 1f - Mathf.Exp(-zoomSmooth * dt));
        }

        private void HandleMovementAndJump(float dt)
        {
            Vector2 moveInput = ReadMoveAxes();
            bool sprint = IsShiftHeld();
            bool jumpPressed = WasSpacePressed();

            Quaternion yawRot = Quaternion.Euler(0f, yaw, 0f);
            Vector3 desiredDir = yawRot * new Vector3(moveInput.x, 0f, moveInput.y);
            if (desiredDir.sqrMagnitude > 1f) desiredDir.Normalize();

            float speed = sprint ? sprintSpeed : moveSpeed;
            Vector3 targetHoriz = desiredDir * speed;
            horizontalVel = Vector3.Lerp(horizontalVel, targetHoriz, 1f - Mathf.Exp(-moveAccel * dt));

            if (controller.isGrounded)
            {
                groundedTimer = coyoteTime;
                if (verticalVel < 0f) verticalVel = -2.5f;
            }
            else
            {
                groundedTimer -= dt;
            }

            if (jumpPressed && groundedTimer > 0f)
            {
                verticalVel = Mathf.Sqrt(2f * Mathf.Abs(gravity) * Mathf.Max(0.1f, jumpHeight));
                groundedTimer = 0f;
            }

            verticalVel += gravity * dt;

            transform.rotation = yawRot;
            Vector3 motion = (horizontalVel + Vector3.up * verticalVel) * dt;
            controller.Move(motion);
        }

        private void UpdateFirstPersonCamera()
        {
            if (targetCamera == null)
            {
                targetCamera = Camera.main;
                if (targetCamera == null) return;
            }

            targetCamera.transform.position = transform.position + eyeOffset;
            targetCamera.transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
            targetCamera.fieldOfView = currentFov;
        }

        private void OnGUI()
        {
            if (!showHud || !Application.isPlaying) return;

            if (hudBoxStyle == null)
            {
                hudBoxStyle = new GUIStyle(GUI.skin.box);
                hudTextStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 12,
                    normal = { textColor = new Color(0.95f, 0.96f, 0.98f, 1f) }
                };
            }

            string cursorState = (wantCursorLocked && Cursor.lockState == CursorLockMode.Locked)
                ? "Hidden & Locked (Mouse Look ON)"
                : (wantCursorLocked ? "Click Game View to Lock" : "Visible & Unlocked");
            string sunInfo = sunLight != null ? $"Yaw {sunYaw:F0}° / Pitch {sunPitch:F0}°" : "N/A";
            string text =
                $"<b>Stage Explorer (1st Person)</b>  [H: HUD Toggle]\n" +
                $"WASD: Move (+Shift Sprint) | Space: Jump\n" +
                $"Mouse: Look | Wheel: FOV Zoom ({currentFov:F0}° / {minFov:F0}°~{maxFov:F0}°)\n" +
                $"ESC: Cursor -> <b>{cursorState}</b>\n" +
                $"Q / E: Sun Dir (+Ctrl Pitch) -> <b>{sunInfo}</b>";

            GUI.color = new Color(0.06f, 0.08f, 0.11f, 0.72f);
            GUI.Box(new Rect(14f, 14f, 385f, 92f), GUIContent.none, hudBoxStyle);
            GUI.color = Color.white;
            GUI.Label(new Rect(24f, 20f, 370f, 84f), text, hudTextStyle);
        }

        private static Vector2 ReadMoveAxes()
        {
            Vector2 v = Vector2.zero;
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.wKey.isPressed || kb.upArrowKey.isPressed) v.y += 1f;
                if (kb.sKey.isPressed || kb.downArrowKey.isPressed) v.y -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) v.x += 1f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) v.x -= 1f;
                return v;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) v.y += 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) v.y -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) v.x += 1f;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) v.x -= 1f;
#endif
            return v;
        }

        private static bool WasSpacePressed()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null) return kb.spaceKey.wasPressedThisFrame;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKeyDown(KeyCode.Space);
#else
            return false;
#endif
        }

        private static bool WasEscapePressed()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null) return kb.escapeKey.wasPressedThisFrame;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKeyDown(KeyCode.Escape);
#else
            return false;
#endif
        }

        private static bool WasLeftMousePressed()
        {
#if ENABLE_INPUT_SYSTEM
            var m = Mouse.current;
            if (m != null) return m.leftButton.wasPressedThisFrame;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetMouseButtonDown(0);
#else
            return false;
#endif
        }

        private static bool WasKeyPressedH()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null) return kb.hKey.wasPressedThisFrame;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKeyDown(KeyCode.H);
#else
            return false;
#endif
        }

        private static bool IsKeyHeldQ()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null) return kb.qKey.isPressed;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKey(KeyCode.Q);
#else
            return false;
#endif
        }

        private static bool IsKeyHeldE()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null) return kb.eKey.isPressed;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKey(KeyCode.E);
#else
            return false;
#endif
        }

        private static bool IsShiftHeld()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null) return kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
#else
            return false;
#endif
        }

        private static bool IsCtrlHeld()
        {
#if ENABLE_INPUT_SYSTEM
            var kb = Keyboard.current;
            if (kb != null) return kb.leftCtrlKey.isPressed || kb.rightCtrlKey.isPressed;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
#else
            return false;
#endif
        }

        private static Vector2 ReadMouseDelta()
        {
#if ENABLE_INPUT_SYSTEM
            var m = Mouse.current;
            if (m != null) return m.delta.ReadValue();
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            return new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 12f;
#else
            return Vector2.zero;
#endif
        }

        private static float ReadMouseScrollY()
        {
#if ENABLE_INPUT_SYSTEM
            var m = Mouse.current;
            if (m != null) return m.scroll.ReadValue().y / 120f;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            return Input.mouseScrollDelta.y;
#else
            return 0f;
#endif
        }

        private static float NormalizeAngle(float deg)
        {
            while (deg > 180f) deg -= 360f;
            while (deg < -180f) deg += 360f;
            return deg;
        }
    }
}
