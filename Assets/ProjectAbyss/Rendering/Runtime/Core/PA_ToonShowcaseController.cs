using UnityEngine;

namespace ProjectAbyss.Rendering
{
    /// <summary>
    /// Interactive showcase camera & light controller for the Toon TA test scene.
    /// - Right-Click Drag: Orbit
    /// - Shift + Right-Click Drag: Pan
    /// - Mouse Wheel: Smooth proportional Zoom (0.08m macro closeup .. 15.0m wide)
    /// - Tab: Cycle Character Focus (Hifumi / Myeongseong)
    /// - Q / E: Rotate Key Light
    /// - R: Reset Pan Offset
    /// </summary>
    public sealed class PA_ToonShowcaseController : MonoBehaviour
    {
        [Header("Targets (Press Tab in Play Mode to Switch Focus)")]
        public Transform CharacterTarget;
        public Transform[] CharacterTargets;
        public int ActiveTargetIndex = 0;
        public Transform KeyLightTransform;

        [Header("Auto Turntable / Light Sweep")]
        public bool AutoRotateLight = false;
        public float LightRotationSpeed = 28f;
        public bool AutoOrbitCamera = false;
        public float CameraOrbitSpeed = 16f;

        [Header("Global Surface Debug View (0 = Normal Render)")]
        public PA_DebugMode GlobalSurfaceDebug = PA_DebugMode.Off;

        [Header("Interactive Controls (Play Mode)")]
        public float OrbitDistance = 2.15f;
        public float MinZoomDistance = 0.08f;
        public float MaxZoomDistance = 15.0f;
        public float ZoomSpeedFactor = 0.84f;
        public float OrbitHeight = 0.85f;
        public float OrbitYaw = 180f;
        public float OrbitPitch = 6f;
        public float PanSpeed = 0.08f;

        private Vector3 panOffset = Vector3.zero;

        private void OnEnable()
        {
            var cam = GetComponent<Camera>();
            if (cam != null && cam.nearClipPlane > 0.02f)
            {
                cam.nearClipPlane = 0.015f;
            }
        }

        private void OnValidate()
        {
            Shader.SetGlobalFloat(ShaderPropertyIDs.GlobalDebugMode, (float)GlobalSurfaceDebug);
        }

        private void OnDisable()
        {
            Shader.SetGlobalFloat(ShaderPropertyIDs.GlobalDebugMode, 0f);
        }

        private void Update()
        {
            Shader.SetGlobalFloat(ShaderPropertyIDs.GlobalDebugMode, (float)GlobalSurfaceDebug);

            if (Input.GetKeyDown(KeyCode.Tab) && CharacterTargets != null && CharacterTargets.Length > 0)
            {
                ActiveTargetIndex = (ActiveTargetIndex + 1) % CharacterTargets.Length;
                if (CharacterTargets[ActiveTargetIndex] != null)
                {
                    CharacterTarget = CharacterTargets[ActiveTargetIndex];
                    panOffset = Vector3.zero;
                }
            }

            if (AutoRotateLight && KeyLightTransform != null)
            {
                KeyLightTransform.Rotate(Vector3.up, LightRotationSpeed * Time.deltaTime, Space.World);
            }

            var cam = Camera.main != null ? Camera.main : GetComponent<Camera>();
            if (CharacterTarget != null && cam != null)
            {
                if (cam.nearClipPlane > 0.02f) cam.nearClipPlane = 0.015f;

                if (AutoOrbitCamera)
                {
                    OrbitYaw += CameraOrbitSpeed * Time.deltaTime;
                }

                bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                if (Input.GetMouseButton(1))
                {
                    float mx = Input.GetAxis("Mouse X");
                    float my = Input.GetAxis("Mouse Y");

                    if (shiftHeld)
                    {
                        // Shift + Right-Click: Pan camera focus along camera right/up
                        float scale = PanSpeed * Mathf.Max(0.15f, OrbitDistance);
                        Transform camT = cam.transform;
                        panOffset -= camT.right * (mx * scale);
                        panOffset -= camT.up * (my * scale);
                    }
                    else
                    {
                        // Right-Click: Orbit camera
                        OrbitYaw   += mx * 3.5f;
                        OrbitPitch -= my * 2.5f;
                        OrbitPitch = Mathf.Clamp(OrbitPitch, -40f, 65f);
                    }
                }

                if (Input.GetKeyDown(KeyCode.R))
                {
                    panOffset = Vector3.zero;
                }

                // Exponential proportional zoom so both macro eye closeup (0.08m) and wide shot (15m) feel effortless
                float scroll = Input.mouseScrollDelta.y;
                if (Mathf.Abs(scroll) > 0.001f)
                {
                    OrbitDistance *= Mathf.Pow(Mathf.Clamp(ZoomSpeedFactor, 0.5f, 0.98f), scroll);
                    OrbitDistance = Mathf.Clamp(OrbitDistance, MinZoomDistance, MaxZoomDistance);
                }

                // Quick light rotation with Q / E keys
                if (KeyLightTransform != null)
                {
                    if (Input.GetKey(KeyCode.Q)) KeyLightTransform.Rotate(Vector3.up, -65f * Time.deltaTime, Space.World);
                    if (Input.GetKey(KeyCode.E)) KeyLightTransform.Rotate(Vector3.up,  65f * Time.deltaTime, Space.World);
                }

                Vector3 focus = CharacterTarget.position + Vector3.up * OrbitHeight + panOffset;
                Quaternion rot = Quaternion.Euler(OrbitPitch, OrbitYaw, 0f);
                cam.transform.position = focus - rot * Vector3.forward * OrbitDistance;
                cam.transform.LookAt(focus);
            }
        }
    }
}
