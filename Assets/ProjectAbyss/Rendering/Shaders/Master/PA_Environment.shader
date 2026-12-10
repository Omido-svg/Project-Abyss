Shader "ProjectAbyss/Toon/Environment"
{
    Properties
    {
        [Header(Surface Inputs)]
        [MainTexture] _BaseMap ("Base Map (UV0)", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (0.75, 0.77, 0.82, 1)
        [Toggle] _AlphaClip ("Alpha Clip", Float) = 0
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.5
        [Toggle] _UseNormalMap ("Use Normal Map", Float) = 0
        [Normal] _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Scale", Range(0, 2)) = 1.0
        [HDR] _EmissionColor ("Emission Color", Color) = (0, 0, 0, 1)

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
            #define PA_SHADER_ENVIRONMENT 1
            #include "../Passes/PA_ToonSharedPasses.hlsl"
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
            #pragma vertex PA_OutlineVert
            #pragma fragment PA_OutlineFrag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #define PA_SHADER_ENVIRONMENT 1
            #include "../Passes/PA_ToonSharedPasses.hlsl"
            ENDHLSL
        }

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
            #define PA_SHADER_ENVIRONMENT 1
            #include "../Passes/PA_ToonSharedPasses.hlsl"
            ENDHLSL
        }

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
            #define PA_SHADER_ENVIRONMENT 1
            #include "../Passes/PA_ToonSharedPasses.hlsl"
            ENDHLSL
        }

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
            #define PA_SHADER_ENVIRONMENT 1
            #include "../Passes/PA_ToonSharedPasses.hlsl"
            ENDHLSL
        }
    }

    CustomEditor "ProjectAbyss.Rendering.Editor.PA_ToonShaderGUI"
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}
