using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace ProjectAbyss.Rendering
{
    /// <summary>
    /// TA #03 — Character-Only Lighting Controller.
    /// Separates character key lighting from environment lighting via URP Rendering Layers
    /// and/or explicit C# directional light parameter propagation.
    /// </summary>
    [ExecuteAlways]
    public sealed class CharacterLightingController : MonoBehaviour
    {
        [Header("TA #03 — Character Key Light Isolation")]
        [SerializeField] private Light characterKeyLight;
        [SerializeField] private Light environmentSunLight;
        [SerializeField] private bool enableCharacterLightOverride = true;
        [SerializeField] private bool syncRenderingLayers = true;
        [SerializeField] private uint environmentRenderingLayerMask = 1u << 0; // Default
        [SerializeField] private uint characterRenderingLayerMask   = 1u << 1; // Light Layer 1

        public bool IsOverrideActive => enableCharacterLightOverride && characterKeyLight != null && characterKeyLight.isActiveAndEnabled;

        public Vector3 GetKeyLightDirectionWS()
        {
            Light l = characterKeyLight != null ? characterKeyLight : environmentSunLight;
            if (l != null) return -l.transform.forward;
            return new Vector3(0.35f, 0.65f, 0.67f).normalized;
        }

        public Color GetKeyLightColorLinear()
        {
            Light l = characterKeyLight != null ? characterKeyLight : environmentSunLight;
            if (l != null) return (l.color * l.intensity).linear;
            return Color.white;
        }

        public void SetLights(Light charLight, Light envLight)
        {
            characterKeyLight = charLight;
            environmentSunLight = envLight;
            ApplyLightLayers();
        }

        public void ApplyLightLayers()
        {
            if (!syncRenderingLayers) return;

            if (characterKeyLight != null)
            {
                var uld = characterKeyLight.GetUniversalAdditionalLightData();
                if (uld != null)
                {
                    uld.renderingLayers = characterRenderingLayerMask;
                }
            }

            if (environmentSunLight != null)
            {
                var uld = environmentSunLight.GetUniversalAdditionalLightData();
                if (uld != null)
                {
                    uld.renderingLayers = environmentRenderingLayerMask;
                }
            }
        }

        public void AssignCharacterRendererLayers(Renderer[] renderers)
        {
            if (!syncRenderingLayers || renderers == null) return;
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null)
                {
                    renderers[i].renderingLayerMask = characterRenderingLayerMask;
                }
            }
        }

        private void OnEnable()
        {
            ApplyLightLayers();
        }
    }
}
