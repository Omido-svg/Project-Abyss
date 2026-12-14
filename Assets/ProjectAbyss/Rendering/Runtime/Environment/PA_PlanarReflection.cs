using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ProjectAbyss.Rendering
{
    /// <summary>
    /// Lightweight URP Planar Reflection controller for Stage 1 shallow creek water.
    /// Renders a mirrored camera view into an off-screen RenderTexture and binds
    /// _PA_PlanarReflectionTex / _PA_HasPlanarReflection globally for ProjectAbyss/Toon/Water.
    /// Safe in both Edit Mode and Play Mode; falls back cleanly to Skybox/Probe if disabled.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class PA_PlanarReflection : MonoBehaviour
    {
        [Header("Reflection Settings")]
        [SerializeField] private int textureWidth = 768;
        [SerializeField] private int textureHeight = 432;
        [SerializeField] private float clipPlaneOffset = 0.04f;
        [SerializeField] private LayerMask reflectLayers = ~0;
        [SerializeField] private bool renderShadows = false;
        [SerializeField] private float maxRenderDistance = 420f;

        private Camera reflectionCamera;
        private RenderTexture reflectionRT;
        private static bool isRenderingReflection;

        private static readonly int PlanarTexId = Shader.PropertyToID("_PA_PlanarReflectionTex");
        private static readonly int HasPlanarId = Shader.PropertyToID("_PA_HasPlanarReflection");

        private void OnEnable()
        {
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

        private void Cleanup()
        {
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
        /// Explicit render entry point usable both by RenderPipelineManager and Editor offline captures.
        /// </summary>
        public void RenderForCamera(Camera srcCam)
        {
            if (isRenderingReflection || srcCam == null) return;
            if (srcCam.cameraType == CameraType.Reflection || srcCam.cameraType == CameraType.Preview) return;
            if (srcCam == reflectionCamera) return;

            EnsureResources();
            if (reflectionCamera == null || reflectionRT == null) return;

            isRenderingReflection = true;
            try
            {
                Vector3 planePos = transform.position;
                Vector3 planeNormal = Vector3.up;

                // Mirror plane equation: N·X + d = 0
                float d = -Vector3.Dot(planeNormal, planePos) - clipPlaneOffset;
                Vector4 reflectionPlane = new Vector4(planeNormal.x, planeNormal.y, planeNormal.z, d);

                Matrix4x4 reflMat = CalculateReflectionMatrix(reflectionPlane);

                reflectionCamera.CopyFrom(srcCam);
                reflectionCamera.enabled = false;
                reflectionCamera.farClipPlane = Mathf.Min(srcCam.farClipPlane, maxRenderDistance);
                reflectionCamera.cullingMask = reflectLayers & ~(1 << LayerMask.NameToLayer("Water"));
                reflectionCamera.worldToCameraMatrix = srcCam.worldToCameraMatrix * reflMat;

                // Oblique near-clip plane at water surface so underwater geometry is cleanly clipped
                Vector4 clipPlaneCamSpace = CameraSpacePlane(reflectionCamera, planePos, planeNormal, 1f);
                reflectionCamera.projectionMatrix = srcCam.CalculateObliqueMatrix(clipPlaneCamSpace);

                reflectionCamera.targetTexture = reflectionRT;
                reflectionCamera.transform.position = reflMat.MultiplyPoint(srcCam.transform.position);

                var urpData = reflectionCamera.GetUniversalAdditionalCameraData();
                if (urpData != null)
                {
                    urpData.renderShadows = renderShadows;
                    urpData.renderPostProcessing = false;
                }

                // Invert backface culling while rendering mirrored geometry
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

                Shader.SetGlobalTexture(PlanarTexId, reflectionRT);
                Shader.SetGlobalFloat(HasPlanarId, 1f);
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
            RenderForCamera(cam);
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
