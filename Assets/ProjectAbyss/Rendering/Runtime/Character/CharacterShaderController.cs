using System.Collections.Generic;
using UnityEngine;

namespace ProjectAbyss.Rendering
{
    /// <summary>
    /// Unified per-character runtime controller aggregating Head Direction (#10, #11, #15),
    /// Environment Shadow Probe (#04), Character-Only Light (#03), and Character Render ID (#09, #12, #16).
    /// Updates one MaterialPropertyBlock per child Renderer after animation evaluation in LateUpdate
    /// without instantiating Materials or causing per-frame GC allocations.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterRenderIdentity))]
    [RequireComponent(typeof(CharacterHeadDirectionProvider))]
    [RequireComponent(typeof(EnvironmentShadowProbe))]
    public sealed class CharacterShaderController : MonoBehaviour
    {
        [Header("Profiles & Scene Lighting")]
        [SerializeField] private CharacterRenderProfile renderProfile;
        [SerializeField] private RenderQualityProfile qualityProfile;
        [SerializeField] private CharacterLightingController lightingController;

        [Header("Runtime Feature Overrides")]
        [SerializeField] private bool enablePropertyPush = true;
        [SerializeField] private Color runtimeEmission = Color.black;

        private CharacterRenderIdentity identity;
        private CharacterHeadDirectionProvider headProvider;
        private EnvironmentShadowProbe envProbe;
        private readonly List<Renderer> managedRenderers = new List<Renderer>(16);
        private MaterialPropertyBlock sharedMpb;

        public CharacterRenderProfile RenderProfile => renderProfile;
        public IReadOnlyList<Renderer> ManagedRenderers => managedRenderers;

        public void Configure(
            CharacterRenderProfile profile,
            RenderQualityProfile quality,
            CharacterLightingController lightCtrl)
        {
            renderProfile = profile;
            qualityProfile = quality;
            lightingController = lightCtrl;
            EnsureComponents();
            if (profile != null) headProvider.ConfigureFromProfile(profile);
            RefreshRenderers();
            PushProperties();
        }

        public void SetRuntimeEmission(Color hdrColor)
        {
            runtimeEmission = hdrColor;
        }

        public void RefreshRenderers()
        {
            managedRenderers.Clear();
            GetComponentsInChildren(true, managedRenderers);
            if (envProbe != null) envProbe.RefreshHierarchyCache();
            if (lightingController != null)
            {
                lightingController.AssignCharacterRendererLayers(managedRenderers.ToArray());
            }
        }

        private void EnsureComponents()
        {
            if (identity == null)     identity     = GetComponent<CharacterRenderIdentity>();
            if (headProvider == null) headProvider = GetComponent<CharacterHeadDirectionProvider>();
            if (envProbe == null)     envProbe     = GetComponent<EnvironmentShadowProbe>();
            if (sharedMpb == null)    sharedMpb    = new MaterialPropertyBlock();
        }

        private void OnEnable()
        {
            EnsureComponents();
            if (renderProfile != null) headProvider.ConfigureFromProfile(renderProfile);
            if (lightingController == null) lightingController = FindFirstObjectByType<CharacterLightingController>();
            RefreshRenderers();
            PushProperties();
        }

        private void LateUpdate()
        {
            if (!enablePropertyPush) return;
            EnsureComponents();

            headProvider.RefreshDirections();

            bool runProbe = qualityProfile == null || qualityProfile.EnableEnvironmentShadowProbe;
            if (runProbe)
            {
                envProbe.TickProbe(Time.deltaTime);
            }

            PushProperties();
        }

        public void PushProperties()
        {
            if (managedRenderers.Count == 0) RefreshRenderers();
            EnsureComponents();

            int charId = identity.CharacterId;
            Vector3 fwd = headProvider.HeadForwardWS;
            Vector3 rgt = headProvider.HeadRightWS;
            Vector3 up  = headProvider.HeadUpWS;

            bool useCharLight = lightingController != null && lightingController.IsOverrideActive;
            Vector3 charLightDir = useCharLight ? lightingController.GetKeyLightDirectionWS() : Vector3.up;
            Color   charLightCol = useCharLight ? lightingController.GetKeyLightColorLinear() : Color.white;

            for (int i = 0; i < managedRenderers.Count; i++)
            {
                var r = managedRenderers[i];
                if (r == null) continue;

                r.GetPropertyBlock(sharedMpb);
                sharedMpb.SetFloat(ShaderPropertyIDs.CharacterID, charId);
                sharedMpb.SetVector(ShaderPropertyIDs.HeadForwardWS, new Vector4(fwd.x, fwd.y, fwd.z, 0f));
                sharedMpb.SetVector(ShaderPropertyIDs.HeadRightWS,   new Vector4(rgt.x, rgt.y, rgt.z, 0f));
                sharedMpb.SetVector(ShaderPropertyIDs.HeadUpWS,      new Vector4(up.x,  up.y,  up.z,  0f));

                sharedMpb.SetVector(ShaderPropertyIDs.ShadowStates,        envProbe.ShadowStates);
                sharedMpb.SetVector(ShaderPropertyIDs.ShadowSampleHeights, envProbe.SampleHeightsWS);

                sharedMpb.SetFloat(ShaderPropertyIDs.UseCharLightOverride, useCharLight ? 1f : 0f);
                if (useCharLight)
                {
                    sharedMpb.SetVector(ShaderPropertyIDs.CharLightDirWS, new Vector4(charLightDir.x, charLightDir.y, charLightDir.z, 0f));
                    sharedMpb.SetColor(ShaderPropertyIDs.CharLightColor, charLightCol);
                }

                if (runtimeEmission.maxColorComponent > 0.0001f)
                {
                    sharedMpb.SetColor(ShaderPropertyIDs.EmissionColor, runtimeEmission);
                }

                r.SetPropertyBlock(sharedMpb);
            }
        }
    }
}
