Shader "ProjectAbyss/Toon/Environment"
{
    Properties
    {
        [Header(Surface Inputs)]
        [MainTexture] _BaseMap ("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (0.75, 0.77, 0.82, 1)
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull Mode", Float) = 2
        [Toggle] _AlphaClip ("Alpha Clip", Float) = 0
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.5
        [Toggle] _PA_SkipShadowCaster ("Skip Shadow Caster (Skylight Glass)", Float) = 0

        [Header(Multi UV Routing)]
        [Enum(UV0,0,UV1,1,UV2,2)] _BaseUVSet ("Base Map UV Set", Float) = 0
        [Enum(UV0,0,UV1,1,UV2,2)] _BumpUVSet ("Normal Map UV Set", Float) = 0
        [Enum(UV0,0,UV1,1,UV2,2)] _RoughnessUVSet ("Roughness Map UV Set", Float) = 0
        [Enum(UV0,0,UV1,1,UV2,2)] _EmissionUVSet ("Emission Map UV Set", Float) = 0

        [Header(PBR Toon Surface Maps)]
        [Toggle] _UseNormalMap ("Use Normal Map", Float) = 0
        [Normal] _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Scale", Range(0, 2)) = 1.0
        _Metallic ("Metallic", Range(0, 1)) = 0.0
        _Smoothness ("Smoothness (1 - Roughness)", Range(0, 1)) = 0.25
        [Toggle] _UseRoughnessMap ("Use Roughness Map (Inverted to Smoothness)", Float) = 0
        _RoughnessMap ("Roughness Map (Linear)", 2D) = "white" {}
        _RoughnessRemapMin ("Roughness Remap Min", Range(0, 1)) = 0.0
        _RoughnessRemapMax ("Roughness Remap Max", Range(0, 1)) = 1.0
        [Toggle] _UseOcclusionMap ("Use Occlusion Map", Float) = 0
        [NoScaleOffset] _OcclusionMap ("Occlusion Map (Linear)", 2D) = "white" {}
        _OcclusionStrength ("Occlusion Strength", Range(0, 1)) = 1.0

        [Header(Emission and Backdrop)]
        [Toggle] _UseEmissionMap ("Use Emission Map", Float) = 0
        _EmissionMap ("Emission Map", 2D) = "white" {}
        [HDR] _EmissionColor ("Emission Color", Color) = (0, 0, 0, 1)
        _EmissionStrength ("Emission Strength", Range(0, 10)) = 1.0
        _PA_UnlitBlend ("Unlit Backdrop Blend", Range(0, 1)) = 0.0

        [Header(Detail Texture)]
        [Toggle] _UseDetailMap ("Use Detail Albedo Map", Float) = 0
        _DetailAlbedoMap ("Detail Albedo Map", 2D) = "gray" {}
        _DetailStrength ("Detail Strength", Range(0, 1)) = 0.25

        [HideInInspector] _PA_MaterialRole ("Material Role", Float) = 4
        [Toggle] _PA_HasRegionMask ("Has Optional Region Mask", Float) = 0
        [NoScaleOffset] _RegionMask ("Optional Region Mask RGB", 2D) = "black" {}

        [Header(Toon Lighting TA 01 and 02)]
        [Toggle] _PA_UseDiffuseRampTex ("Use Diffuse Ramp LUT", Float) = 1
        [NoScaleOffset] _PA_DiffuseRamp ("Diffuse Ramp LUT", 2D) = "white" {}
        _PA_ShadowThreshold ("Shadow Threshold", Range(0.05, 0.95)) = 0.48
        _PA_ShadowSoftness ("Shadow Softness", Range(0.002, 0.4)) = 0.08
        _PA_LitTint ("Lit Tint", Color) = (1.0, 0.99, 0.97, 1.0)
        _PA_DefaultShadowTint ("Environment Shadow Tint", Color) = (0.48, 0.52, 0.62, 1)
        _PA_IndirectStrength ("Indirect Strength", Range(0, 1.5)) = 0.35
        _PA_IndirectMinFloor ("Indirect Min Floor", Range(0, 0.5)) = 0.10
        [Toggle] _PA_ReceiveUrpShadows ("Receive URP Shadows", Float) = 1

        [Toggle] _PA_UseSpecularRampTex ("Use Specular Ramp LUT", Float) = 0
        [NoScaleOffset] _PA_SpecularRamp ("Specular Ramp LUT", 2D) = "white" {}
        _PA_SpecSoftness ("Specular Softness", Range(0.005, 0.3)) = 0.08
        [Toggle] _PA_EnableRegionShadowTint ("Enable Region Shadow Tint", Float) = 0
        [Toggle] _PA_EnableRegionSpecular ("Enable Region Specular", Float) = 0
        _PA_RegionSpecStrength ("Spec Strength (W=Env)", Vector) = (0, 0, 0, 0.08)
        _PA_RegionSpecExponent ("Spec Exponent (W=Env)", Vector) = (16, 16, 16, 24)
        _PA_RegionSpecThreshold ("Spec Threshold (W=Env)", Vector) = (0.8, 0.8, 0.8, 0.82)
        _PA_DefaultSpecColor ("Env Specular Color", Color) = (0.9, 0.92, 0.96, 1)

        [Header(Environment Stylized Variation and Rim)]
        [Enum(Off,0,MultiplyBase,1,MultiplyEmission,2,UnlitVertexColor,3)] _PA_VertexColorMode ("Vertex Color Mode", Float) = 0
        _PA_VertexColorStrength ("Vertex Color Strength", Range(0, 1)) = 1.0
        [Toggle] _PA_EnableWorldNoise ("Enable World Noise Variation", Float) = 0
        _PA_NoiseScale ("World Noise Scale (XYZ)", Vector) = (0.35, 0.35, 0.35, 0)
        _PA_NoiseStrength ("World Noise Strength", Range(0, 1)) = 0.25
        _PA_NoiseColorA ("World Noise Dark Tint", Color) = (0.78, 0.82, 0.80, 1)
        _PA_NoiseColorB ("World Noise Light Tint", Color) = (1.12, 1.14, 1.10, 1)
        [Toggle] _PA_EnableHeightHaze ("Enable Height Haze", Float) = 0
        _PA_HeightHazeMinY ("Height Haze Min Y (m)", Float) = 0.5
        _PA_HeightHazeMaxY ("Height Haze Max Y (m)", Float) = 14.0
        _PA_HeightHazeStrength ("Height Haze Strength", Range(0, 1)) = 0.22
        _PA_HeightHazeColor ("Height Haze Color", Color) = (0.062, 0.142, 0.112, 1)
        _PA_RimStrength ("Fresnel Rim Strength", Range(0, 1.5)) = 0.0
        _PA_RimPower ("Fresnel Rim Power", Range(0.5, 8.0)) = 3.5
        _PA_RimColor ("Fresnel Rim Color", Color) = (0.75, 0.85, 0.95, 1)
        _PA_EnvReflectStrength ("Env Reflection Strength", Range(0, 1.5)) = 0.0

        [Header(Vegetation Wind and Creek Water)]
        [Toggle] _PA_EnableWind ("Enable Vegetation Wind Sway", Float) = 0
        _PA_WindSpeed ("Wind Speed", Range(0, 6)) = 1.8
        _PA_WindAmplitude ("Wind Amplitude (m)", Range(0, 0.25)) = 0.03
        _PA_WindFrequency ("Wind Spatial Frequency", Range(0.05, 3)) = 0.5
        [Toggle] _PA_EnableWaterFlow ("Enable Water Dual-Scroll Normals", Float) = 0
        _PA_WaterFlowSpeed ("Water Flow Speed (XY=A, ZW=B)", Vector) = (0.03, 0.06, -0.02, 0.04)
        _PA_WaterFresnelColor ("Water Sky Fresnel Color", Color) = (0.45, 0.58, 0.68, 1)

        [Header(Optional Prop Outline)]
        [Toggle] _PA_EnableOutline ("Enable Outline", Float) = 0
        _PA_OutlineWidth ("Outline Width (m)", Range(0.0, 0.02)) = 0.002
        [Toggle] _PA_EnableColoredOutline ("Enable Colored Outline", Float) = 1
        _PA_OutlineDarkness ("Outline Darkness", Range(0.05, 0.8)) = 0.35
        _PA_OutlineSaturation ("Outline Saturation Boost", Range(0.5, 2.0)) = 1.1
        _PA_OutlineMinBrightness ("Outline Min Brightness", Range(0.0, 0.15)) = 0.02
        _PA_OutlineFallbackColor ("Outline Solid Fallback", Color) = (0.08, 0.08, 0.10, 1)
        [Toggle] _PA_EnableOutlineCompensation ("Enable Distance/FOV Comp", Float) = 1
        _PA_OutlineRefDistance ("Outline Ref Distance (m)", Range(0.5, 10.0)) = 3.0
        _PA_OutlineRefFovTan ("Outline Ref Tan(FOV/2)", Range(0.1, 1.5)) = 0.4663
        _PA_OutlineCompensationRange ("Outline Comp Min/Max (XY)", Vector) = (0.35, 2.5, 0, 0)
        _PA_OutlineZOffset ("Outline Depth Pullback", Range(0.0, 10.0)) = 0.5

        [Enum(Off,0,BaseColor,1,NormalWS,13,DiffuseRamp,15,Specular,16)]
        _PA_DebugMode ("Surface Debug View", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
            "PA_ToonTier" = "Environment"
        }

        Pass
        {
            Name "PA_Forward_Env"
            Tags { "LightMode" = "UniversalForward" }
            Cull [_Cull]
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PA_EnvForwardVert
            #pragma fragment PA_EnvForwardFrag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma multi_compile_fragment _ _LIGHT_LAYERS
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "../03_Passes/PA_EnvironmentPasses.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "PA_Outline"
            Tags { "LightMode" = "PA_Outline" }
            Cull Front
            ZWrite On
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PA_EnvOutlineVert
            #pragma fragment PA_EnvOutlineFrag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "../03_Passes/PA_EnvironmentPasses.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PA_EnvShadowCasterVert
            #pragma fragment PA_EnvShadowCasterFrag
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing
            #include "../03_Passes/PA_EnvironmentPasses.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PA_EnvDepthOnlyVert
            #pragma fragment PA_EnvDepthOnlyFrag
            #pragma multi_compile_instancing
            #include "../03_Passes/PA_EnvironmentPasses.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull [_Cull]

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex PA_EnvDepthNormalsVert
            #pragma fragment PA_EnvDepthNormalsFrag
            #pragma multi_compile_instancing
            #include "../03_Passes/PA_EnvironmentPasses.hlsl"
            ENDHLSL
        }
    }

    CustomEditor "ProjectAbyss.Rendering.Editor.PA_ToonShaderGUI"
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
