using UnityEngine;

namespace ProjectAbyss.Rendering
{
    [CreateAssetMenu(fileName = "PA_RegionMaterialProfile", menuName = "ProjectAbyss/Rendering/Region Material Profile")]
    public sealed class RegionMaterialProfile : ScriptableObject
    {
        [Header("TA #13 — Region Shadow Tints (R=Skin, G=Leather, B=Metal, Remainder=Cloth)")]
        public Color SkinShadowTint    = new Color(0.80f, 0.58f, 0.56f, 1f);
        public Color LeatherShadowTint = new Color(0.46f, 0.44f, 0.52f, 1f);
        public Color MetalShadowTint   = new Color(0.38f, 0.42f, 0.52f, 1f);
        public Color DefaultShadowTint = new Color(0.54f, 0.53f, 0.62f, 1f);

        [Header("TA #14 — Region Specular Strength / Exponent / Threshold")]
        public Vector4 SpecularStrength  = new Vector4(0.06f, 0.38f, 0.90f, 0.04f);
        public Vector4 SpecularExponent  = new Vector4(18f,   28f,   52f,   12f);
        public Vector4 SpecularThreshold = new Vector4(0.86f, 0.72f, 0.55f, 0.90f);

        [Header("TA #14 — Region Specular Colors")]
        public Color SkinSpecColor    = new Color(1.00f, 0.92f, 0.88f, 1f);
        public Color LeatherSpecColor = new Color(0.95f, 0.94f, 0.98f, 1f);
        public Color MetalSpecColor   = new Color(1.00f, 0.94f, 0.78f, 1f);
        public Color DefaultSpecColor = new Color(0.84f, 0.86f, 0.92f, 1f);

        public void ApplyToMaterial(Material mat)
        {
            if (mat == null) return;
            if (mat.HasProperty(ShaderPropertyIDs.SkinShadowTint))
                mat.SetColor(ShaderPropertyIDs.SkinShadowTint, SkinShadowTint);
            if (mat.HasProperty(ShaderPropertyIDs.LeatherShadowTint))
                mat.SetColor(ShaderPropertyIDs.LeatherShadowTint, LeatherShadowTint);
            if (mat.HasProperty(ShaderPropertyIDs.MetalShadowTint))
                mat.SetColor(ShaderPropertyIDs.MetalShadowTint, MetalShadowTint);
            if (mat.HasProperty(ShaderPropertyIDs.DefaultShadowTint))
                mat.SetColor(ShaderPropertyIDs.DefaultShadowTint, DefaultShadowTint);

            if (mat.HasProperty(ShaderPropertyIDs.RegionSpecStrength))
                mat.SetVector(ShaderPropertyIDs.RegionSpecStrength, SpecularStrength);
            if (mat.HasProperty(ShaderPropertyIDs.RegionSpecExponent))
                mat.SetVector(ShaderPropertyIDs.RegionSpecExponent, SpecularExponent);
            if (mat.HasProperty(ShaderPropertyIDs.RegionSpecThreshold))
                mat.SetVector(ShaderPropertyIDs.RegionSpecThreshold, SpecularThreshold);

            if (mat.HasProperty(ShaderPropertyIDs.SkinSpecColor))
                mat.SetColor(ShaderPropertyIDs.SkinSpecColor, SkinSpecColor);
            if (mat.HasProperty(ShaderPropertyIDs.LeatherSpecColor))
                mat.SetColor(ShaderPropertyIDs.LeatherSpecColor, LeatherSpecColor);
            if (mat.HasProperty(ShaderPropertyIDs.MetalSpecColor))
                mat.SetColor(ShaderPropertyIDs.MetalSpecColor, MetalSpecColor);
            if (mat.HasProperty(ShaderPropertyIDs.DefaultSpecColor))
                mat.SetColor(ShaderPropertyIDs.DefaultSpecColor, DefaultSpecColor);
        }
    }
}
