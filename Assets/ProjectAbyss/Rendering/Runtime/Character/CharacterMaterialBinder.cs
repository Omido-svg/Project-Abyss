using UnityEngine;

namespace ProjectAbyss.Rendering
{
    /// <summary>
    /// Applies shared ToonLightingProfile, RegionMaterialProfile, and CharacterRenderProfile
    /// consistently across a character's materials without duplicating shaders.
    /// </summary>
    public static class CharacterMaterialBinder
    {
        public static void ApplyProfiles(Material mat, PA_MaterialRole role, CharacterRenderProfile charProfile)
        {
            if (mat == null) return;

            if (mat.HasProperty(ShaderPropertyIDs.MaterialRole))
                mat.SetFloat(ShaderPropertyIDs.MaterialRole, (float)role);

            if (charProfile == null) return;

            if (charProfile.LightingProfile != null)
                charProfile.LightingProfile.ApplyToMaterial(mat);
            if (charProfile.RegionProfile != null)
                charProfile.RegionProfile.ApplyToMaterial(mat);

            if (mat.HasProperty(ShaderPropertyIDs.OutlineWidth))
                mat.SetFloat(ShaderPropertyIDs.OutlineWidth, charProfile.OutlineBaseWidth);
            if (mat.HasProperty(ShaderPropertyIDs.OutlineDarkness))
                mat.SetFloat(ShaderPropertyIDs.OutlineDarkness, charProfile.OutlineDarkness);

            if (role == PA_MaterialRole.Face)
            {
                if (mat.HasProperty(ShaderPropertyIDs.FaceBendStrength))
                    mat.SetFloat(ShaderPropertyIDs.FaceBendStrength, charProfile.FaceBendStrength);
                if (mat.HasProperty(ShaderPropertyIDs.BangsShadowStrength))
                    mat.SetFloat(ShaderPropertyIDs.BangsShadowStrength, charProfile.BangsShadowStrength);
                if (mat.HasProperty(ShaderPropertyIDs.BangsAzimuthSign))
                    mat.SetFloat(ShaderPropertyIDs.BangsAzimuthSign, charProfile.BangsAzimuthSign);
                if (mat.HasProperty(ShaderPropertyIDs.BangsShadowTint))
                    mat.SetColor(ShaderPropertyIDs.BangsShadowTint, charProfile.BangsShadowTint);
                if (mat.HasProperty(ShaderPropertyIDs.EyeOverlayOpacity))
                    mat.SetFloat(ShaderPropertyIDs.EyeOverlayOpacity, charProfile.EyeOverlayOpacity);
                if (mat.HasProperty(ShaderPropertyIDs.EyeMinDepthGap))
                    mat.SetFloat(ShaderPropertyIDs.EyeMinDepthGap, charProfile.EyeMinDepthGap);
                if (mat.HasProperty(ShaderPropertyIDs.EyeMaxDepthGap))
                    mat.SetFloat(ShaderPropertyIDs.EyeMaxDepthGap, charProfile.EyeMaxDepthGap);
            }
            else if (role == PA_MaterialRole.Hair)
            {
                if (mat.HasProperty(ShaderPropertyIDs.HairSpecMode))
                    mat.SetFloat(ShaderPropertyIDs.HairSpecMode, charProfile.HairSpecMode);
                if (mat.HasProperty(ShaderPropertyIDs.HairSpecStrength))
                    mat.SetFloat(ShaderPropertyIDs.HairSpecStrength, charProfile.HairSpecStrength);
            }
        }
    }
}
