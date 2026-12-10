using UnityEngine;

namespace ProjectAbyss.Rendering
{
    [CreateAssetMenu(fileName = "PA_ToonLightingProfile", menuName = "ProjectAbyss/Rendering/Toon Lighting Profile")]
    public sealed class ToonLightingProfile : ScriptableObject
    {
        [Header("TA #01 — Diffuse Ramp")]
        public bool UseDiffuseRampTexture = true;
        public Texture2D DiffuseRampLUT;
        [Range(0.05f, 0.95f)] public float ShadowThreshold = 0.50f;
        [Range(0.002f, 0.40f)] public float ShadowSoftness = 0.04f;
        public Color LitTint = new Color(1.0f, 0.99f, 0.97f, 1.0f);

        [Header("TA #02 — Specular Ramp")]
        public bool UseSpecularRampTexture = true;
        public Texture2D SpecularRampLUT;
        [Range(0.005f, 0.30f)] public float SpecularSoftness = 0.04f;

        [Header("Indirect & Ambient")]
        [Range(0f, 1.5f)] public float IndirectStrength = 0.28f;
        [Range(0f, 0.5f)] public float IndirectMinFloor = 0.14f;

        public void ApplyToMaterial(Material mat)
        {
            if (mat == null) return;
            if (mat.HasProperty(ShaderPropertyIDs.UseDiffuseRampTex))
                mat.SetFloat(ShaderPropertyIDs.UseDiffuseRampTex, UseDiffuseRampTexture && DiffuseRampLUT != null ? 1f : 0f);
            if (DiffuseRampLUT != null && mat.HasProperty(ShaderPropertyIDs.DiffuseRamp))
                mat.SetTexture(ShaderPropertyIDs.DiffuseRamp, DiffuseRampLUT);
            if (mat.HasProperty(ShaderPropertyIDs.ShadowThreshold))
                mat.SetFloat(ShaderPropertyIDs.ShadowThreshold, ShadowThreshold);
            if (mat.HasProperty(ShaderPropertyIDs.ShadowSoftness))
                mat.SetFloat(ShaderPropertyIDs.ShadowSoftness, ShadowSoftness);
            if (mat.HasProperty(ShaderPropertyIDs.LitTint))
                mat.SetColor(ShaderPropertyIDs.LitTint, LitTint);
            if (mat.HasProperty(ShaderPropertyIDs.UseSpecularRampTex))
                mat.SetFloat(ShaderPropertyIDs.UseSpecularRampTex, UseSpecularRampTexture && SpecularRampLUT != null ? 1f : 0f);
            if (SpecularRampLUT != null && mat.HasProperty(ShaderPropertyIDs.SpecularRamp))
                mat.SetTexture(ShaderPropertyIDs.SpecularRamp, SpecularRampLUT);
            if (mat.HasProperty(ShaderPropertyIDs.IndirectStrength))
                mat.SetFloat(ShaderPropertyIDs.IndirectStrength, IndirectStrength);
        }
    }
}
