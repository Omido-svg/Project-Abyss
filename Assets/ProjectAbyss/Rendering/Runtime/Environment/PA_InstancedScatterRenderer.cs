using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ProjectAbyss.Rendering
{
    /// <summary>
    /// Renders PA_InstancedScatterData via Graphics.RenderMeshInstanced with per-chunk
    /// frustum culling and distance LOD0/LOD1 switching.
    /// Works identically in both Edit Mode and Play Mode.
    /// Renders on Layer 2 (Ignore Raycast) by default so PA_PlanarReflection cleanly skips grass/scatter.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class PA_InstancedScatterRenderer : MonoBehaviour
    {
        [SerializeField] private PA_InstancedScatterData scatterData;
        [SerializeField] private int renderLayer = 2; // Ignore Raycast (excluded from Planar Reflection)
        [SerializeField] private bool enableFrustumCulling = true;

        private readonly Plane[] frustumPlanes = new Plane[6];

        public PA_InstancedScatterData ScatterData
        {
            get => scatterData;
            set => scatterData = value;
        }

        private void OnEnable()
        {
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        }

        private void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
        }

        private void OnBeginCameraRendering(ScriptableRenderContext context, Camera cam)
        {
            if (scatterData == null || scatterData.groups == null || cam == null) return;
            // Skip cameras that mask out our scatter layer (such as PA_PlanarReflection!)
            if ((cam.cullingMask & (1 << renderLayer)) == 0) return;
            if (cam.cameraType == CameraType.Preview) return;

            SubmitForCamera(cam);
        }

        /// <summary>
        /// Explicit submission hook usable both by URP beginCameraRendering and offline benchmarks.
        /// </summary>
        public void SubmitForCamera(Camera cam)
        {
            if (scatterData == null || scatterData.groups == null || cam == null) return;

            Vector3 camPos = cam.transform.position;
            if (enableFrustumCulling)
                GeometryUtility.CalculateFrustumPlanes(cam, frustumPlanes);

            var groups = scatterData.groups;
            for (int g = 0; g < groups.Count; g++)
            {
                var grp = groups[g];
                if (grp.lod0Mesh == null || grp.lod0Materials == null || grp.chunks == null) continue;

                float lod1DistSq = grp.lod1SwitchDistance * grp.lod1SwitchDistance;
                float maxDistSq = grp.maxRenderDistance * grp.maxRenderDistance;
                bool hasLod1 = grp.lod1Mesh != null && grp.lod1Materials != null && grp.lod1Materials.Length > 0;

                for (int c = 0; c < grp.chunks.Count; c++)
                {
                    var chunk = grp.chunks[c];
                    if (chunk.matrices == null || chunk.matrices.Length == 0) continue;

                    if (enableFrustumCulling && !GeometryUtility.TestPlanesAABB(frustumPlanes, chunk.worldBounds))
                        continue;

                    float distSq = chunk.worldBounds.SqrDistance(camPos);
                    if (distSq > maxDistSq) continue;

                    bool useLod1 = hasLod1 && distSq >= lod1DistSq;
                    Mesh mesh = useLod1 ? grp.lod1Mesh : grp.lod0Mesh;
                    Material[] mats = useLod1 ? grp.lod1Materials : grp.lod0Materials;
                    int subCount = Mathf.Min(mesh.subMeshCount, mats.Length);

                    for (int s = 0; s < subCount; s++)
                    {
                        var mat = mats[s];
                        if (mat == null) continue;

                        var rp = new RenderParams(mat)
                        {
                            camera = cam,
                            layer = renderLayer,
                            shadowCastingMode = grp.shadowCastingMode,
                            receiveShadows = grp.receiveShadows,
                            worldBounds = chunk.worldBounds
                        };
                        Graphics.RenderMeshInstanced(rp, mesh, s, chunk.matrices);
                    }
                }
            }
        }
    }
}
