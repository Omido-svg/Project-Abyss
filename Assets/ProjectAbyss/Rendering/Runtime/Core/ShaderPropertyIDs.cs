using UnityEngine;

namespace ProjectAbyss.Rendering
{
    public enum PA_MaterialRole
    {
        Body = 0,
        Face = 1,
        Hair = 2,
        Weapon = 3,
        Environment = 4
    }

    public enum PA_DebugMode
    {
        Off = 0,
        BaseColor = 1,
        RegionRGB = 2,
        RegionSkin = 3,
        RegionLeather = 4,
        RegionMetal = 5,
        RegionDefault = 6,
        FaceMask = 7,
        EyeMask = 8,
        BangsRGB = 9,
        BangsInterp = 10,
        HairWidth = 11,
        HairFlow = 12,
        NormalWS = 13,
        FaceBentNormal = 14,
        DiffuseRamp = 15,
        Specular = 16,
        EnvShadow = 17,
        CharacterID = 18
    }

    public enum PA_ScreenDebugMode
    {
        Off = 0,
        CharacterID = 1,
        BangsFlag = 2,
        CharacterNormal = 3,
        CharacterDepth = 4,
        InnerEdge = 5,
        DepthRim = 6
    }

    /// <summary>
    /// Single source of truth for all Project Abyss Toon Rendering shader property IDs.
    /// </summary>
    public static class ShaderPropertyIDs
    {
        // Global RenderGraph Buffer Textures & Debug
        public static readonly int CharBufferTex         = Shader.PropertyToID("_PA_CharBufferTex");
        public static readonly int CharDepthTex          = Shader.PropertyToID("_PA_CharDepthTex");
        public static readonly int GlobalDebugMode       = Shader.PropertyToID("_PA_GlobalDebugMode");

        // Surface & Masks
        public static readonly int BaseMap               = Shader.PropertyToID("_BaseMap");
        public static readonly int BaseColor             = Shader.PropertyToID("_BaseColor");
        public static readonly int BumpMap               = Shader.PropertyToID("_BumpMap");
        public static readonly int UseNormalMap          = Shader.PropertyToID("_UseNormalMap");
        public static readonly int RegionMask            = Shader.PropertyToID("_RegionMask");
        public static readonly int FaceCharacterMask     = Shader.PropertyToID("_FaceCharacterMask");
        public static readonly int FaceEffectMask        = Shader.PropertyToID("_FaceEffectMask");
        public static readonly int HairBangsMask         = Shader.PropertyToID("_PA_HairBangsMask");
        public static readonly int HairAnisoShift        = Shader.PropertyToID("_PA_HairAnisoShift");
        public static readonly int HairAngelRing         = Shader.PropertyToID("_PA_HairAngelRing");
        public static readonly int HairStrandWidthMap    = Shader.PropertyToID("_PA_HairStrandWidthMap");

        // Role & Validity Flags
        public static readonly int MaterialRole          = Shader.PropertyToID("_PA_MaterialRole");
        public static readonly int HasRegionMask         = Shader.PropertyToID("_PA_HasRegionMask");
        public static readonly int HasHairWidth          = Shader.PropertyToID("_PA_HasHairWidth");
        public static readonly int UseHairWidthTexFallback = Shader.PropertyToID("_PA_UseHairWidthTexFallback");
        public static readonly int HasBangsMask          = Shader.PropertyToID("_PA_HasBangsMask");
        public static readonly int DebugMode             = Shader.PropertyToID("_PA_DebugMode");

        // Lighting & Ramps (#01, #02)
        public static readonly int DiffuseRamp           = Shader.PropertyToID("_PA_DiffuseRamp");
        public static readonly int SpecularRamp          = Shader.PropertyToID("_PA_SpecularRamp");
        public static readonly int UseDiffuseRampTex     = Shader.PropertyToID("_PA_UseDiffuseRampTex");
        public static readonly int UseSpecularRampTex    = Shader.PropertyToID("_PA_UseSpecularRampTex");
        public static readonly int ShadowThreshold       = Shader.PropertyToID("_PA_ShadowThreshold");
        public static readonly int ShadowSoftness        = Shader.PropertyToID("_PA_ShadowSoftness");
        public static readonly int LitTint               = Shader.PropertyToID("_PA_LitTint");
        public static readonly int IndirectStrength      = Shader.PropertyToID("_PA_IndirectStrength");
        public static readonly int ReceiveUrpShadows     = Shader.PropertyToID("_PA_ReceiveUrpShadows");

        // Character-Only Lighting (#03)
        public static readonly int UseCharLightOverride  = Shader.PropertyToID("_PA_UseCharLightOverride");
        public static readonly int CharLightDirWS        = Shader.PropertyToID("_PA_CharLightDirWS");
        public static readonly int CharLightColor        = Shader.PropertyToID("_PA_CharLightColor");

        // Environment Shadow Probe (#04)
        public static readonly int EnableEnvShadow       = Shader.PropertyToID("_PA_EnableEnvShadow");
        public static readonly int EnvShadowStrength     = Shader.PropertyToID("_PA_EnvironmentShadowStrength");
        public static readonly int ShadowStates          = Shader.PropertyToID("_PA_ShadowStates");
        public static readonly int ShadowSampleHeights   = Shader.PropertyToID("_PA_ShadowSampleHeights");

        // Region Shadow Tint & Specular (#13, #14)
        public static readonly int EnableRegionShadowTint = Shader.PropertyToID("_PA_EnableRegionShadowTint");
        public static readonly int SkinShadowTint        = Shader.PropertyToID("_PA_SkinShadowTint");
        public static readonly int LeatherShadowTint     = Shader.PropertyToID("_PA_LeatherShadowTint");
        public static readonly int MetalShadowTint       = Shader.PropertyToID("_PA_MetalShadowTint");
        public static readonly int DefaultShadowTint     = Shader.PropertyToID("_PA_DefaultShadowTint");

        public static readonly int EnableRegionSpecular  = Shader.PropertyToID("_PA_EnableRegionSpecular");
        public static readonly int RegionSpecStrength    = Shader.PropertyToID("_PA_RegionSpecStrength");
        public static readonly int RegionSpecExponent    = Shader.PropertyToID("_PA_RegionSpecExponent");
        public static readonly int RegionSpecThreshold   = Shader.PropertyToID("_PA_RegionSpecThreshold");
        public static readonly int SkinSpecColor         = Shader.PropertyToID("_PA_SkinSpecColor");
        public static readonly int LeatherSpecColor      = Shader.PropertyToID("_PA_LeatherSpecColor");
        public static readonly int MetalSpecColor        = Shader.PropertyToID("_PA_MetalSpecColor");
        public static readonly int DefaultSpecColor      = Shader.PropertyToID("_PA_DefaultSpecColor");

        // Face & Bangs (#10, #11, #12)
        public static readonly int EnableFaceNormalBend  = Shader.PropertyToID("_PA_EnableFaceNormalBend");
        public static readonly int FaceBendStrength      = Shader.PropertyToID("_PA_FaceBendStrength");
        public static readonly int EnableBangsShadow     = Shader.PropertyToID("_PA_EnableBangsShadow");
        public static readonly int BangsShadowStrength   = Shader.PropertyToID("_PA_BangsShadowStrength");
        public static readonly int BangsAzimuthSign      = Shader.PropertyToID("_PA_BangsAzimuthSign");
        public static readonly int BangsShadowTint       = Shader.PropertyToID("_PA_BangsShadowTint");
        public static readonly int HeadForwardWS         = Shader.PropertyToID("_PA_HeadForwardWS");
        public static readonly int HeadRightWS           = Shader.PropertyToID("_PA_HeadRightWS");
        public static readonly int HeadUpWS              = Shader.PropertyToID("_PA_HeadUpWS");
        public static readonly int EnableEyeOverlay      = Shader.PropertyToID("_PA_EnableEyeOverlay");
        public static readonly int EyeOverlayOpacity     = Shader.PropertyToID("_PA_EyeOverlayOpacity");
        public static readonly int EyeMinDepthGap        = Shader.PropertyToID("_PA_EyeMinDepthGap");
        public static readonly int EyeMaxDepthGap        = Shader.PropertyToID("_PA_EyeMaxDepthGap");

        // Hair (#15)
        public static readonly int HairSpecMode          = Shader.PropertyToID("_PA_HairSpecMode");
        public static readonly int HairSpecStrength      = Shader.PropertyToID("_PA_HairSpecStrength");
        public static readonly int HairSpecExponent      = Shader.PropertyToID("_PA_HairSpecExponent");
        public static readonly int HairSpecThreshold     = Shader.PropertyToID("_PA_HairSpecThreshold");
        public static readonly int HairShiftStrength     = Shader.PropertyToID("_PA_HairShiftStrength");

        // Outline (#05~#08)
        public static readonly int EnableOutline         = Shader.PropertyToID("_PA_EnableOutline");
        public static readonly int OutlineWidth          = Shader.PropertyToID("_PA_OutlineWidth");
        public static readonly int EnableColoredOutline  = Shader.PropertyToID("_PA_EnableColoredOutline");
        public static readonly int OutlineDarkness       = Shader.PropertyToID("_PA_OutlineDarkness");
        public static readonly int EnableOutlineComp     = Shader.PropertyToID("_PA_EnableOutlineCompensation");
        public static readonly int EnableHairStrandWidth = Shader.PropertyToID("_PA_EnableHairStrandWidth");

        // Identity
        public static readonly int CharacterID           = Shader.PropertyToID("_PA_CharacterID");
        public static readonly int EmissionColor         = Shader.PropertyToID("_EmissionColor");

        // Screen Stylization (#09, #16)
        public static readonly int EnableInnerEdge       = Shader.PropertyToID("_PA_EnableInnerEdge");
        public static readonly int EdgeIntensity         = Shader.PropertyToID("_PA_EdgeIntensity");
        public static readonly int EdgeThickness         = Shader.PropertyToID("_PA_EdgeThickness");
        public static readonly int EdgeDepthThreshold    = Shader.PropertyToID("_PA_EdgeDepthThreshold");
        public static readonly int EdgeNormalThreshold   = Shader.PropertyToID("_PA_EdgeNormalThreshold");
        public static readonly int EdgeColor             = Shader.PropertyToID("_PA_EdgeColor");

        public static readonly int EnableDepthRim        = Shader.PropertyToID("_PA_EnableDepthRim");
        public static readonly int RimIntensity          = Shader.PropertyToID("_PA_RimIntensity");
        public static readonly int RimPixelOffset        = Shader.PropertyToID("_PA_RimPixelOffset");
        public static readonly int RimDepthThreshold     = Shader.PropertyToID("_PA_RimDepthThreshold");
        public static readonly int RimWidthScale         = Shader.PropertyToID("_PA_RimWidthScale");
        public static readonly int RimColor              = Shader.PropertyToID("_PA_RimColor");
        public static readonly int RimLightDirSS         = Shader.PropertyToID("_PA_RimLightDirSS");
        public static readonly int RimLightDirWS         = Shader.PropertyToID("_PA_RimLightDirWS");
        public static readonly int ScreenDebugMode       = Shader.PropertyToID("_PA_ScreenDebugMode");
    }
}
