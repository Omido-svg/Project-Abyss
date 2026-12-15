using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ProjectAbyss.Rendering
{
    /// <summary>
    /// High-performance URP Planar Reflection controller for Stage 1 shallow creek water.
    /// Optimizations for fixed-arena / battle 3D backgrounds:
    /// - Excludes Water (Layer 4) and Instanced Scatter grass/trees/stones (Layer 2)
    /// - Renders at 512x288 with shadows off
    /// - Dirty-check caching: skips re-render completely (0.00ms) when camera and sun are stationary
    /// - Distance cutoff & configurable frame throttling while moving
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class PA_PlanarReflection : MonoBehaviour
    {
        [Header("Reflection Settings")]
        [SerializeField] private int textureWidth = 512;
        [SerializeField] private int textureHeight = 288;
        [SerializeField] private float clipPlaneOffset = 0.04f;
        [SerializeField] private LayerMask reflectLayers = ~((1 << 2) | (1 << 4)); // Exclude IgnoreRaycast(Scatter) & Water
        [SerializeField] private bool renderShadows = false;
        [SerializeField] private float maxRenderDistance = 320f;

        [Header("Performance Controls")]
        [SerializeField] private float maxCameraDistanceToWater = 35f;
        [SerializeField] private bool cacheWhenStationary = true;
        [SerializeField] private int updateIntervalFrames = 2;

        private Camera reflectionCamera;
        private RenderTexture reflectionRT;
        private static bool isRenderingReflection;

        private bool hasCachedFrame;
        private Vector3 lastCamPos;
        private Quaternion lastCamRot;
        private float lastCamFov;
        private Quaternion lastSunRot;
        private int frameCounter;

        private static readonly int PlanarTexId = Shader.PropertyToID("_PA_PlanarReflectionTex");
        private static readonly int HasPlanarId = Shader.PropertyToID("_PA_HasPlanarReflection");

        private void OnEnable()
        {
            hasCachedFrame = false;
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            Shader.SetGlobalFloat(HasPlanarId, 0f);
            Cleanup();
        }

        private void OnDestroy()
        {
            Cleanup();
        }

        public void InvalidateCache() => hasCachedFrame = false;

        private void Cleanup()
        {
            hasCachedFrame = false;
            if (reflectionCamera != null)
            {
                reflectionCamera.targetTexture = null;
                if (Application.isPlaying) Destroy(reflectionCamera.gameObject);
                else DestroyImmediate(reflectionCamera.gameObject);
                reflectionCamera = null;
            }
            if (reflectionRT != null)
            {
                reflectionRT.Release();
                if (Application.isPlaying) Destroy(reflectionRT);
                else DestroyImmediate(reflectionRT);
                reflectionRT = null;
            }
        }

        private void EnsureResources()
        {
            int w = Mathf.Clamp(textureWidth, 128, 1024);
            int h = Mathf.Clamp(textureHeight, 128, 1024);

            if (reflectionRT == null || reflectionRT.width != w || reflectionRT.height != h)
            {
                if (reflectionRT != null)
                {
                    reflectionRT.Release();
                    if (Application.isPlaying) Destroy(reflectionRT);
                    else DestroyImmediate(reflectionRT);
                }
                reflectionRT = new RenderTexture(w, h, 16, RenderTextureFormat.DefaultHDR)
                {
                    name = "PA_PlanarReflectionRT",
                    useMipMap = false,
                    autoGenerateMips = false,
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear
                };
                reflectionRT.Create();
                hasCachedFrame = false;
            }

            if (reflectionCamera == null)
            {
                var camGo = new GameObject("__PA_PlanarReflectionCam")
                {
                    hideFlags = HideFlags.HideAndDontSave
                };
                reflectionCamera = camGo.AddComponent<Camera>();
                reflectionCamera.enabled = false;
                var urp = camGo.AddComponent<UniversalAdditionalCameraData>();
                urp.renderPostProcessing = false;
                urp.renderShadows = renderShadows;
                urp.requiresDepthOption = CameraOverrideOption.Off;
                urp.requiresColorOption = CameraOverrideOption.Off;
            }
        }

        /// <summary>
        /// Renders the planar reflection if dirty or forced. Returns true if an actual render occurred.
        /// </summary>
        public bool RenderForCamera(Camera srcCam, bool forceRender = false)
        {
            if (isRenderingReflection || srcCam == null) return false;
            if (srcCam.cameraType == CameraType.Reflection || srcCam.cameraType == CameraType.Preview) return false;
            if (srcCam == reflectionCamera) return false;

            EnsureResources();
            if (reflectionCamera == null || reflectionRT == null) return false;

            Vector3 camPos = srcCam.transform.position;
            if (!forceRender && maxCameraDistanceToWater > 0f)
            {
                float distToWater = Vector3.Distance(camPos, transform.position);
                if (distToWater > maxCameraDistanceToWater && hasCachedFrame)
                {
                    Shader.SetGlobalTexture(PlanarTexId, reflectionRT);
                    Shader.SetGlobalFloat(HasPlanarId, 1f);
                    return false;
                }
            }

            Quaternion camRot = srcCam.transform.rotation;
            float camFov = srcCam.fieldOfView;
            Quaternion sunRot = RenderSettings.sun != null ? RenderSettings.sun.transform.rotation : Quaternion.identity;

            if (!forceRender && cacheWhenStationary && hasCachedFrame)
            {
                bool camStatic = (camPos - lastCamPos).sqrMagnitude < 1e-5f
                                 && Quaternion.Angle(camRot, lastCamRot) < 0.05f
                                 && Mathf.Abs(camFov - lastCamFov) < 0.05f;
                bool sunStatic = Quaternion.Angle(sunRot, lastSunRot) < 0.05f;
                if (camStatic && sunStatic)
                {
                    Shader.SetGlobalTexture(PlanarTexId, reflectionRT);
                    Shader.SetGlobalFloat(HasPlanarId, 1f);
                    return false;
                }

                frameCounter++;
                if (updateIntervalFrames > 1 && (frameCounter % updateIntervalFrames) != 0)
                {
                    Shader.SetGlobalTexture(PlanarTexId, reflectionRT);
                    Shader.SetGlobalFloat(HasPlanarId, 1f);
                    return false;
                }
            }

            isRenderingReflection = true;
            try
            {
                Vector3 planePos = transform.position;
                Vector3 planeNormal = Vector3.up;

                float d = -Vector3.Dot(planeNormal, planePos) - clipPlaneOffset;
                Vector4 reflectionPlane = new Vector4(planeNormal.x, planeNormal.y, planeNormal.z, d);
                Matrix4x4 reflMat = CalculateReflectionMatrix(reflectionPlane);

                reflectionCamera.CopyFrom(srcCam);
                reflectionCamera.enabled = false;
                reflectionCamera.farClipPlane = Mathf.Min(srcCam.farClipPlane, maxRenderDistance);
                // Strictly exclude Water (4) and Scatter/IgnoreRaycast (2)
                int waterLayer = LayerMask.NameToLayer("Water");
                int mask = reflectLayers.value & ~(1 << 2);
                if (waterLayer >= 0) mask &= ~(1 << waterLayer);
                reflectionCamera.cullingMask = mask;
                reflectionCamera.worldToCameraMatrix = srcCam.worldToCameraMatrix * reflMat;

                Vector4 clipPlaneCamSpace = CameraSpacePlane(reflectionCamera, planePos, planeNormal, 1f);
                reflectionCamera.projectionMatrix = srcCam.CalculateObliqueMatrix(clipPlaneCamSpace);
                reflectionCamera.targetTexture = reflectionRT;
                reflectionCamera.transform.position = reflMat.MultiplyPoint(camPos);

                var urpData = reflectionCamera.GetUniversalAdditionalCameraData();
                if (urpData != null)
                {
                    urpData.renderShadows = renderShadows;
                    urpData.renderPostProcessing = false;
                }

                bool prevInvert = GL.invertCulling;
                GL.invertCulling = true;
                try
                {
                    reflectionCamera.Render();
                }
                finally
                {
                    GL.invertCulling = prevInvert;
                }

                lastCamPos = camPos;
                lastCamRot = camRot;
                lastCamFov = camFov;
                lastSunRot = sunRot;
                hasCachedFrame = true;

                Shader.SetGlobalTexture(PlanarTexId, reflectionRT);
                Shader.SetGlobalFloat(HasPlanarId, 1f);
                return true;
            }
            finally
            {
                isRenderingReflection = false;
            }
        }

        private void OnBeginCameraRendering(ScriptableRenderContext context, Camera cam)
        {
            if (isRenderingReflection || cam == null || cam == reflectionCamera) return;
            if (cam.cameraType != CameraType.Game && cam.cameraType != CameraType.SceneView) return;
            RenderForCamera(cam, false);
        }

        private Vector4 CameraSpacePlane(Camera cam, Vector3 pos, Vector3 normal, float sideSign)
        {
            Vector3 offsetPos = pos + normal * clipPlaneOffset;
            Matrix4x4 m = cam.worldToCameraMatrix;
            Vector3 cpos = m.MultiplyPoint(offsetPos);
            Vector3 cnormal = m.MultiplyVector(normal).normalized * sideSign;
            return new Vector4(cnormal.x, cnormal.y, cnormal.z, -Vector3.Dot(cpos, cnormal));
        }

        private static Matrix4x4 CalculateReflectionMatrix(Vector4 plane)
        {
            Matrix4x4 m = Matrix4x4.identity;
            m.m00 = 1f - 2f * plane.x * plane.x;
            m.m01 = -2f * plane.x * plane.y;
            m.m02 = -2f * plane.x * plane.z;
            m.m03 = -2f * plane.x * plane.w;

            m.m10 = -2f * plane.y * plane.x;
            m.m11 = 1f - 2f * plane.y * plane.y;
            m.m12 = -2f * plane.y * plane.z;
            m.m13 = -2f * plane.y * plane.w;

            m.m20 = -2f * plane.z * plane.x;
            m.m21 = -2f * plane.z * plane.y;
            m.m22 = 1f - 2f * plane.z * plane.z;
            m.m23 = -2f * plane.z * plane.w;
            return m;
        }
    }
}
