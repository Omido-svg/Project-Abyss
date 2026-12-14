Shader "ProjectAbyss/Toon/Character High"
{
    Properties
    {
        [Header(Surface Inputs)]
        [MainTexture] _BaseMap ("Base Map (UV0)", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        [Toggle] _AlphaClip ("Alpha Clip", Float) = 0
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.5
        [Toggle] _UseNormalMap ("Use Normal Map", Float) = 0
        [Normal] _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Scale", Range(0, 2)) = 1.0
        [HDR] _EmissionColor ("Emission Color", Color) = (0, 0, 0, 1)

        [Header(Role and Masks)]
        [Enum(Body,0,Face,1,Hair,2,Weapon,3,Environment,4)] _PA_MaterialRole ("Material Role", Float) = 0
        [Toggle] _PA_HasRegionMask ("Has Region Mask", Float) = 0
        [NoScaleOffset] _RegionMask ("Region Mask RGB (R=Skin G=Leather B=Metal)", 2D) = "black" {}
        [NoScaleOffset] _FaceCharacterMask ("Face Character Mask RGBA (RGB=Region A=FaceMask)", 2D) = "red" {}
        [NoScaleOffset] _FaceEffectMask ("Face Effect Mask RGBA (RGB=BangsShadow A=EyeMask)", 2D) = "black" {}
        [Toggle] _PA_HasBangsMask ("Has Hair Bangs Mask", Float) = 0
        [NoScaleOffset] _PA_HairBangsMask ("Hair Bangs Mask (UV0)", 2D) = "black" {}

        [Header(Diffuse Ramp TA 01)]
        [Toggle] _PA_UseDiffuseRampTex ("Use Diffuse Ramp LUT", Float) = 1
        [NoScaleOffset] _PA_DiffuseRamp ("Diffuse Ramp LUT", 2D) = "white" {}
        _PA_ShadowThreshold ("Shadow Threshold", Range(0.05, 0.95)) = 0.5
        _PA_ShadowSoftness ("Shadow Softness", Range(0.002, 0.4)) = 0.04
        _PA_LitTint ("Lit Tint", Color) = (1.0, 0.99, 0.98, 1.0)
        _PA_IndirectStrength ("Indirect Strength", Range(0, 1.5)) = 0.25
        _PA_IndirectMinFloor ("Indirect Min Floor", Range(0, 0.5)) = 0.12
        [Toggle] _PA_ReceiveUrpShadows ("Receive URP Shadows", Float) = 0

        [Header(Specular Ramp TA 02)]
        [Toggle] _PA_UseSpecularRampTex ("Use Specular Ramp LUT", Float) = 1
        [NoScaleOffset] _PA_SpecularRamp ("Specular Ramp LUT", 2D) = "white" {}
        _PA_SpecSoftness ("Specular Softness", Range(0.005, 0.3)) = 0.04

        [Header(Character Light TA 03 and Env Shadow TA 04)]
        [Toggle] _PA_UseCharLightOverride ("Use Character Light Override", Float) = 0
        _PA_CharLightDirWS ("Character Light Dir WS", Vector) = (0.35, 0.65, 0.67, 0)
        _PA_CharLightColor ("Character Light Color", Color) = (1, 0.98, 0.96, 1)
        [Toggle] _PA_EnableEnvShadow ("Enable Environment Shadow Probe", Float) = 1
        _PA_EnvironmentShadowStrength ("Env Shadow Strength", Range(0, 1)) = 0.65
        _PA_ShadowStates ("Env Shadow States (Runtime)", Vector) = (0, 0, 0, 0)
        _PA_ShadowSampleHeights ("Env Sample Heights WS (Runtime)", Vector) = (0, 0, 0, 0)

        [Header(Region Shadow Tint TA 13)]
        [Toggle] _PA_EnableRegionShadowTint ("Enable Region Shadow Tint", Float) = 1
        _PA_SkinShadowTint ("Skin Shadow Tint", Color) = (0.76, 0.56, 0.54, 1)
        _PA_LeatherShadowTint ("Leather Shadow Tint", Color) = (0.48, 0.46, 0.52, 1)
        _PA_MetalShadowTint ("Metal Shadow Tint", Color) = (0.42, 0.44, 0.52, 1)
        _PA_DefaultShadowTint ("Default Cloth Shadow Tint", Color) = (0.55, 0.54, 0.62, 1)

        [Header(Region Specular TA 14)]
        [Toggle] _PA_EnableRegionSpecular ("Enable Region Specular", Float) = 1
        _PA_RegionSpecStrength ("Spec Strength (Skin,Leather,Metal,Cloth)", Vector) = (0.06, 0.35, 0.85, 0.04)
        _PA_RegionSpecExponent ("Spec Exponent (Skin,Leather,Metal,Cloth)", Vector) = (18, 28, 48, 12)
        _PA_RegionSpecThreshold ("Spec Threshold (Skin,Leather,Metal,Cloth)", Vector) = (0.86, 0.72, 0.58, 0.90)
        _PA_SkinSpecColor ("Skin Specular Color", Color) = (1.0, 0.92, 0.88, 1)
        _PA_LeatherSpecColor ("Leather Specular Color", Color) = (0.95, 0.94, 0.98, 1)
        _PA_MetalSpecColor ("Metal Specular Color", Color) = (1.0, 0.95, 0.82, 1)
        _PA_DefaultSpecColor ("Cloth Specular Color", Color) = (0.85, 0.86, 0.92, 1)

        [Header(Face Normal TA 10 and Bangs Shadow TA 11)]
        [Toggle] _PA_EnableFaceNormalBend ("Enable Face Normal Bending", Float) = 1
        _PA_FaceBendStrength ("Face Bend Strength", Range(0, 1)) = 0.88
        [Toggle] _PA_EnableBangsShadow ("Enable Bangs Shadow", Float) = 1
        _PA_BangsShadowStrength ("Bangs Shadow Strength", Range(0, 1)) = 0.72
        _PA_BangsAzimuthSign ("Bangs Azimuth Sign (+1/-1)", Float) = 1.0
        _PA_BangsShadowTint ("Bangs Shadow Tint", Color) = (0.72, 0.58, 0.58, 1)
        _PA_HeadForwardWS ("Head Forward WS (Runtime)", Vector) = (0, 0, 1, 0)
        _PA_HeadRightWS ("Head Right WS (Runtime)", Vector) = (1, 0, 0, 0)
        _PA_HeadUpWS ("Head Up WS (Runtime)", Vector) = (0, 1, 0, 0)

        [Header(Eyes Through Bangs TA 12)]
        [Toggle] _PA_EnableEyeOverlay ("Enable Eyes Through Bangs", Float) = 1
        _PA_EyeOverlayOpacity ("Eye Overlay Opacity", Range(0, 1)) = 0.62
        _PA_EyeMinDepthGap ("Eye Min Depth Gap (m)", Range(0.0005, 0.05)) = 0.002
        _PA_EyeMaxDepthGap ("Eye Max Depth Gap (m)", Range(0.02, 0.6)) = 0.25

        [Header(Hair Angel Ring TA 15)]
        [Enum(Off,0,Anisotropic_PathA,1,UV2_AngelRing_PathB,2)] _PA_HairSpecMode ("Hair Specular Mode", Float) = 1
        [NoScaleOffset] _PA_HairAnisoShift ("Hair Aniso Shift (UV2)", 2D) = "gray" {}
        [NoScaleOffset] _PA_HairAngelRing ("Hair Angel Ring (UV2)", 2D) = "black" {}
        _PA_HairSpecStrength ("Hair Spec Strength", Range(0, 2)) = 0.55
        _PA_HairSpecExponent ("Hair Spec Exponent", Range(4, 128)) = 36.0
        _PA_HairSpecThreshold ("Hair Spec Threshold", Range(0.1, 0.95)) = 0.52
        _PA_HairSpecSoftness ("Hair Spec Softness", Range(0.01, 0.4)) = 0.10
        _PA_HairShiftStrength ("Hair Aniso Shift Strength", Range(0, 1.5)) = 0.55
        _PA_HairShiftBias ("Hair Aniso Shift Bias", Range(-0.8, 0.8)) = -0.10
        _PA_HairSpecColorPrimary ("Hair Spec Primary Color", Color) = (0.92, 0.94, 1.0, 1)
        _PA_HairSpecColorSecondary ("Hair Spec Secondary Color", Color) = (0.65, 0.70, 0.85, 1)
        _PA_AngelRingVOffset ("Angel Ring V Offset", Range(-0.5, 0.5)) = -0.10
        _PA_AngelRingVScale ("Angel Ring V Scale", Range(0.25, 3.0)) = 1.25

        [Header(Outline TA 05 to 08)]
        [Toggle] _PA_EnableOutline ("Enable Outline", Float) = 1
        _PA_OutlineWidth ("Outline Base Width (m)", Range(0.0, 0.02)) = 0.0022
        [Toggle] _PA_EnableColoredOutline ("Enable Colored Outline (TA 06)", Float) = 1
        _PA_OutlineDarkness ("Outline Darkness", Range(0.05, 0.8)) = 0.35
        _PA_OutlineSaturation ("Outline Saturation Boost", Range(0.5, 2.0)) = 1.25
        _PA_OutlineMinBrightness ("Outline Min Brightness", Range(0.0, 0.15)) = 0.025
        _PA_OutlineFallbackColor ("Outline Solid Fallback", Color) = (0.08, 0.07, 0.10, 1)
        [Toggle] _PA_EnableOutlineCompensation ("Enable Distance/FOV Comp (TA 07)", Float) = 1
        _PA_OutlineRefDistance ("Outline Ref Distance (m)", Range(0.5, 10.0)) = 2.5
        _PA_OutlineRefFovTan ("Outline Ref Tan(FOV/2)", Range(0.1, 1.5)) = 0.4663
        _PA_OutlineCompensationRange ("Outline Comp Min/Max (XY)", Vector) = (0.35, 2.5, 0, 0)
        [Toggle] _PA_EnableHairStrandWidth ("Enable Hair Strand Width (TA 08)", Float) = 1
        [Toggle] _PA_HasHairWidth ("Has Hair Width Vertex Color G", Float) = 0
        [Toggle] _PA_UseHairWidthTexFallback ("Use Hair Width Texture Fallback", Float) = 0
        [NoScaleOffset] _PA_HairStrandWidthMap ("Hair Strand Width Fallback Map", 2D) = "white" {}
        _PA_HairWidthMin ("Hair Width Min Multiplier", Range(0.0, 0.5)) = 0.12
        _PA_OutlineZOffset ("Outline Depth Pullback", Range(0.0, 10.0)) = 0.5

        [Header(Identity and Debug)]
        _PA_CharacterID ("Character Render ID (Runtime)", Float) = 1
        _PA_DebugMode ("Surface Debug View", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
            "PA_ToonTier" = "High"
        }

        // 1. Main Toon Forward Pass
        Pass
        {
            Name "PA_Forward"
            Tags { "LightMode" = "UniversalForward" }

            Cull Back
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PA_ForwardVert
            #pragma fragment PA_ForwardFrag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma multi_compile_fragment _ _LIGHT_LAYERS
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "../03_Passes/PA_ToonSharedPasses.hlsl"
            ENDHLSL
        }

        // 2. Character Buffer Pass (Invoked by PA_CharacterBufferFeature -> MRT ID/BangsFlag/OctNormal + EyeDepth)
        Pass
        {
            Name "PA_CharacterBuffer"
            Tags { "LightMode" = "PA_CharacterBuffer" }

            Cull Back
            ZWrite Off
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PA_CharBufVert
            #pragma fragment PA_CharBufFrag
            #pragma multi_compile_instancing

            #include "../03_Passes/PA_ToonSharedPasses.hlsl"
            ENDHLSL
        }

        // 3. Inverted Hull Outline Pass (Invoked by PA_OutlineFeature -> TA #05~#08)
        Pass
        {
            Name "PA_Outline"
            Tags { "LightMode" = "PA_Outline" }

            Cull Front
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PA_OutlineVert
            #pragma fragment PA_OutlineFrag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "../03_Passes/PA_ToonSharedPasses.hlsl"
            ENDHLSL
        }

        // 4. Eyes Through Bangs Overlay Pass (Invoked by PA_EyeOverlayFeature -> TA #12)
        Pass
        {
            Name "PA_EyeOverlay"
            Tags { "LightMode" = "PA_EyeOverlay" }

            Cull Back
            ZWrite Off
            ZTest Greater
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PA_EyeOverlayVert
            #pragma fragment PA_EyeOverlayFrag
            #pragma multi_compile_instancing

            #include "../03_Passes/PA_ToonSharedPasses.hlsl"
            ENDHLSL
        }

        // 5. ShadowCaster Pass (Ground Shadow Casting)
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PA_ShadowCasterVert
            #pragma fragment PA_ShadowCasterFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing

            #include "../03_Passes/PA_ToonSharedPasses.hlsl"
            ENDHLSL
        }

        // 6. DepthOnly Pass
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PA_DepthOnlyVert
            #pragma fragment PA_DepthOnlyFrag
            #pragma multi_compile_instancing

            #include "../03_Passes/PA_ToonSharedPasses.hlsl"
            ENDHLSL
        }

        // 7. DepthNormals Pass (URP SSAO compatibility)
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PA_DepthNormalsVert
            #pragma fragment PA_DepthNormalsFrag
            #pragma multi_compile_instancing

            #include "../03_Passes/PA_ToonSharedPasses.hlsl"
            ENDHLSL
        }
    }

    CustomEditor "ProjectAbyss.Rendering.Editor.PA_ToonShaderGUI"
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
