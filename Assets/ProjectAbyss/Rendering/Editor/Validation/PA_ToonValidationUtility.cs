using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ProjectAbyss.Rendering.Editor
{
    public static class PA_ToonValidationUtility
    {
        [MenuItem("ProjectAbyss/Rendering/Validate Active Scene Toon TA Setup")]
        public static void ValidateActiveScene()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== Project Abyss Toon TA Validation ===");

            var rp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            sb.AppendLine($"URP Asset: {(rp != null ? rp.name : "NULL")} | UseRenderingLayers={(rp != null && rp.useRenderingLayers)}");

            var controllers = Object.FindObjectsByType<CharacterShaderController>(FindObjectsSortMode.None);
            sb.AppendLine($"CharacterShaderControllers in Scene: {controllers.Length}");

            int issues = 0;
            foreach (var ctrl in controllers)
            {
                var id = ctrl.GetComponent<CharacterRenderIdentity>();
                var head = ctrl.GetComponent<CharacterHeadDirectionProvider>();
                sb.AppendLine($"  Character '{ctrl.name}': ID={(id != null ? id.CharacterId : 0)} | HeadBone={(head != null && head.HeadBone != null ? head.HeadBone.name : "MISSING")}");
                if (head == null || head.HeadBone == null) issues++;

                foreach (var r in ctrl.GetComponentsInChildren<Renderer>(true))
                {
                    Mesh mesh = null;
                    if (r is SkinnedMeshRenderer smr) mesh = smr.sharedMesh;
                    else if (r.TryGetComponent<MeshFilter>(out var mf)) mesh = mf.sharedMesh;

                    foreach (var mat in r.sharedMaterials)
                    {
                        if (mat == null) continue;
                        if (!mat.HasProperty("_PA_MaterialRole")) continue;
                        int role = Mathf.RoundToInt(mat.GetFloat("_PA_MaterialRole"));
                        sb.AppendLine($"    Renderer '{r.name}' Mat '{mat.name}' Role={(PA_MaterialRole)role}");

                        if (role == (int)PA_MaterialRole.Hair && mesh != null)
                        {
                            bool hasVCol = mesh.colors32 != null && mesh.colors32.Length == mesh.vertexCount;
                            bool hasUV2  = mesh.uv2 != null && mesh.uv2.Length == mesh.vertexCount;
                            sb.AppendLine($"      Hair Mesh Check: verts={mesh.vertexCount} colors32={hasVCol} uv2={hasUV2}");
                            if (!hasVCol || !hasUV2) issues++;
                        }
                    }
                }
            }

            sb.AppendLine($"Validation finished with {issues} issue(s).");
            Debug.Log(sb.ToString());
        }
    }
}
