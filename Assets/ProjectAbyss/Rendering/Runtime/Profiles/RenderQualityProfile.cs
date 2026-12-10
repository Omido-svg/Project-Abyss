using UnityEngine;

namespace ProjectAbyss.Rendering
{
    public enum PA_RenderQualityTier
    {
        High = 0,
        Lite = 1
    }

    [CreateAssetMenu(fileName = "PA_RenderQualityProfile", menuName = "ProjectAbyss/Rendering/Render Quality Profile")]
    public sealed class RenderQualityProfile : ScriptableObject
    {
        public PA_RenderQualityTier QualityTier = PA_RenderQualityTier.High;
        public bool EnableEnvironmentShadowProbe = true;
        public bool EnableOutline = true;
        public bool EnableFaceNormalBending = true;
        public bool EnableBangsShadow = true;
        public bool EnableEyeOverlay = true;
        public bool EnableHairSpecular = true;
        public bool EnableInnerEdge = true;
        public bool EnableDepthRim = true;
    }
}
