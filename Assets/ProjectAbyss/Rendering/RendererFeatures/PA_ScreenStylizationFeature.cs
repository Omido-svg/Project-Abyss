using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace ProjectAbyss.Rendering
{
    /// <summary>
    /// TA #09 (Depth/Normal Inner Edge) & TA #16 (Depth Rim Light) unified URP 17 RenderGraph fullscreen pass.
    /// Operates strictly on Character Buffer IDs so background and outer outlines are never polluted.
    /// </summary>
    public sealed class PA_ScreenStylizationFeature : ScriptableRendererFeature
    {
        [System.Serializable]
        public sealed class Settings
        {
            public RenderPassEvent PassEvent = RenderPassEvent.AfterRenderingOpaques + 2;
            public bool RenderInSceneView = true;

            [Header("TA #09 — Depth/Normal Inner Edge")]
            public bool EnableInnerEdge = true;
            [Range(0f, 1f)] public float EdgeIntensity = 0.42f;
            [Range(0.5f, 3f)] public float EdgeThickness = 1.0f;
            [Range(0.05f, 2f)] public float EdgeDepthThreshold = 0.35f;
            [Range(0.05f, 1.5f)] public float EdgeNormalThreshold = 0.42f;
            public Color EdgeColor = new Color(0.28f, 0.24f, 0.32f, 1f);

            [Header("TA #16 — Depth Rim Light")]
            public bool EnableDepthRim = true;
            [Range(0f, 1.5f)] public float RimIntensity = 0.55f;
            [Range(1f, 12f)] public float RimPixelOffset = 3.5f;
            [Range(0.02f, 1.5f)] public float RimDepthThreshold = 0.14f;
            [Range(0.25f, 2.5f)] public float RimWidthScale = 1.0f;
            [ColorUsage(false, true)] public Color RimColor = new Color(0.95f, 0.92f, 1.0f, 1f);

            [Header("Debug")]
            public PA_ScreenDebugMode DebugMode = PA_ScreenDebugMode.Off;
        }

        [SerializeField] private Settings settings = new Settings();
        [SerializeField, HideInInspector] private Shader stylizationShader;

        private Material runtimeMaterial;
        private PA_ScreenStylizationPass pass;

        public Settings FeatureSettings => settings;

        public override void Create()
        {
            if (stylizationShader == null)
                stylizationShader = Shader.Find("Hidden/ProjectAbyss/ScreenStylization");

            if (stylizationShader != null && runtimeMaterial == null)
                runtimeMaterial = CoreUtils.CreateEngineMaterial(stylizationShader);

            pass = new PA_ScreenStylizationPass(settings);
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (pass == null) return;
            var camType = renderingData.cameraData.cameraType;
            if (camType == CameraType.Preview || camType == CameraType.Reflection) return;
            if (camType == CameraType.SceneView && !settings.RenderInSceneView) return;

            bool anyEnabled = settings.EnableInnerEdge || settings.EnableDepthRim || settings.DebugMode != PA_ScreenDebugMode.Off;
            if (!anyEnabled) return;

            if (stylizationShader == null)
                stylizationShader = Shader.Find("Hidden/ProjectAbyss/ScreenStylization");
            if (runtimeMaterial == null && stylizationShader != null)
                runtimeMaterial = CoreUtils.CreateEngineMaterial(stylizationShader);
            if (runtimeMaterial == null) return;

            pass.renderPassEvent = settings.PassEvent;
            pass.SetMaterial(runtimeMaterial);
            renderer.EnqueuePass(pass);
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(runtimeMaterial);
            runtimeMaterial = null;
        }

        private sealed class PA_ScreenStylizationPass : ScriptableRenderPass
        {
            private readonly Settings settings;
            private Material material;

            private sealed class PassData
            {
                public TextureHandle SourceColor;
                public TextureHandle CharIdNormal;
                public TextureHandle CharDepth;
                public Material Material;
                public Vector2 RimLightDirSS;
                public Vector3 RimLightDirWS;
            }

            public PA_ScreenStylizationPass(Settings settings)
            {
                this.settings = settings;
                profilingSampler = new ProfilingSampler("PA_ScreenStylizationPass");
            }

            public void SetMaterial(Material mat) => material = mat;

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                if (material == null) return;

                var resourceData = frameData.Get<UniversalResourceData>();
                var cameraData   = frameData.Get<UniversalCameraData>();
                var lightData    = frameData.Get<UniversalLightData>();

                if (resourceData.isActiveTargetBackBuffer || !resourceData.activeColorTexture.IsValid())
                    return;

                if (!frameData.Contains<PA_CharacterBufferData>())
                    return;

                var charData = frameData.Get<PA_CharacterBufferData>();
                if (!charData.IsValid || !charData.IdNormalTex.IsValid() || !charData.EyeDepthTex.IsValid())
                    return;

                // Project primary light direction into camera view/screen XY for directional Depth Rim (#16)
                Vector3 lightDirWS = new Vector3(0.4f, 0.7f, 0.6f).normalized;
                if (lightData.mainLightIndex >= 0 && lightData.mainLightIndex < lightData.visibleLights.Length)
                {
                    var vl = lightData.visibleLights[lightData.mainLightIndex];
                    lightDirWS = -((Vector3)vl.localToWorldMatrix.GetColumn(2)).normalized;
                }
                Vector3 lightDirVS = cameraData.GetViewMatrix().MultiplyVector(lightDirWS);
                Vector2 rimDirSS = new Vector2(lightDirVS.x, lightDirVS.y);
                if (rimDirSS.sqrMagnitude < 1e-4f) rimDirSS = new Vector2(1f, 0.35f);
                rimDirSS.Normalize();

                var desc = renderGraph.GetTextureDesc(resourceData.activeColorTexture);
                desc.name = "_PA_ScreenStylizationTemp";
                desc.clearBuffer = false;
                TextureHandle destColor = renderGraph.CreateTexture(desc);

                using (var builder = renderGraph.AddRasterRenderPass<PassData>("PA_ScreenStylizationPass", out var passData, profilingSampler))
                {
                    passData.SourceColor  = resourceData.activeColorTexture;
                    passData.CharIdNormal = charData.IdNormalTex;
                    passData.CharDepth    = charData.EyeDepthTex;
                    passData.Material     = material;
                    passData.RimLightDirSS = rimDirSS;
                    passData.RimLightDirWS = lightDirWS;

                    builder.UseTexture(passData.SourceColor, AccessFlags.Read);
                    builder.UseTexture(passData.CharIdNormal, AccessFlags.Read);
                    builder.UseTexture(passData.CharDepth, AccessFlags.Read);
                    builder.SetRenderAttachment(destColor, 0, AccessFlags.Write);

                    builder.SetRenderFunc((PassData data, RasterGraphContext ctx) =>
                    {
                        var mat = data.Material;
                        mat.SetFloat(ShaderPropertyIDs.EnableInnerEdge, settings.EnableInnerEdge ? 1f : 0f);
                        mat.SetFloat(ShaderPropertyIDs.EdgeIntensity, settings.EdgeIntensity);
                        mat.SetFloat(ShaderPropertyIDs.EdgeThickness, settings.EdgeThickness);
                        mat.SetFloat(ShaderPropertyIDs.EdgeDepthThreshold, settings.EdgeDepthThreshold);
                        mat.SetFloat(ShaderPropertyIDs.EdgeNormalThreshold, settings.EdgeNormalThreshold);
                        mat.SetColor(ShaderPropertyIDs.EdgeColor, settings.EdgeColor);

                        mat.SetFloat(ShaderPropertyIDs.EnableDepthRim, settings.EnableDepthRim ? 1f : 0f);
                        mat.SetFloat(ShaderPropertyIDs.RimIntensity, settings.RimIntensity);
                        mat.SetFloat(ShaderPropertyIDs.RimPixelOffset, settings.RimPixelOffset);
                        mat.SetFloat(ShaderPropertyIDs.RimDepthThreshold, settings.RimDepthThreshold);
                        mat.SetFloat(ShaderPropertyIDs.RimWidthScale, settings.RimWidthScale);
                        mat.SetColor(ShaderPropertyIDs.RimColor, settings.RimColor);
                        mat.SetVector(ShaderPropertyIDs.RimLightDirSS, new Vector4(data.RimLightDirSS.x, data.RimLightDirSS.y, 0f, 0f));
                        mat.SetVector(ShaderPropertyIDs.RimLightDirWS, new Vector4(data.RimLightDirWS.x, data.RimLightDirWS.y, data.RimLightDirWS.z, 0f));
                        mat.SetFloat(ShaderPropertyIDs.ScreenDebugMode, (float)settings.DebugMode);

                        Blitter.BlitTexture(ctx.cmd, data.SourceColor, new Vector4(1f, 1f, 0f, 0f), mat, 0);
                    });
                }

                // Zero-copy URP 17 RenderGraph cameraColor swap
                resourceData.cameraColor = destColor;
            }
        }
    }
}
