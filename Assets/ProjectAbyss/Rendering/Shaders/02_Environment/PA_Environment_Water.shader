Shader "ProjectAbyss/Toon/Water"
{
    Properties
    {
        [Header(Depth Color and Transparency)]
        _ShallowColor ("Shallow Water Color", Color) = (0.18, 0.28, 0.34, 1)
        _DeepColor ("Deep Water Color", Color) = (0.05, 0.10, 0.15, 1)
        _DepthAbsorption ("Depth Color Absorption", Range(0.1, 8.0)) = 2.4
        _EdgeAlphaFade ("Shoreline Alpha Fade Depth (m)", Range(0.01, 1.0)) = 0.08
        _MinOpacity ("Minimum Surface Opacity", Range(0.0, 0.9)) = 0.28
        _MaxOpacity ("Maximum Deep Opacity", Range(0.2, 1.0)) = 0.94

        [Header(Normal Ripples and Refraction)]
        [Normal] _BumpMap ("Ripple Normal Map", 2D) = "bump" {}
        _BumpScale ("Ripple Normal Scale", Range(0.0, 2.0)) = 0.65
        _WaterFlowSpeed ("Dual Flow Speed (XY=A, ZW=B)", Vector) = (0.025, 0.055, -0.018, 0.038)
        _RefractionStrength ("Screen Refraction Strength", Range(0.0, 0.08)) = 0.018

        [Header(Stylized Rock and Shore Foam)]
        _FoamColor ("Foam Color", Color) = (0.86, 0.91, 0.94, 1)
        _FoamDepth ("Foam Intersection Depth (m)", Range(0.02, 1.5)) = 0.24
        _FoamNoiseScale ("Foam Noise Scale", Range(0.5, 16.0)) = 4.2
        _FoamCutoff ("Foam Sharpness Cutoff", Range(0.1, 0.95)) = 0.42
        _FoamRippleFreq ("Foam Ring Frequency", Range(0.0, 40.0)) = 18.0
        _FoamRippleSpeed ("Foam Ring Speed", Range(0.0, 6.0)) = 1.6
        _FoamOpacity ("Foam Opacity", Range(0.0, 1.0)) = 0.82

        [Header(Planar Reflection and Fresnel)]
        _ReflectionStrength ("Reflection Strength", Range(0.0, 1.2)) = 0.78
        _PlanarReflectDistort ("Planar Reflection Distortion", Range(0.0, 0.12)) = 0.028
        _FresnelPower ("Fresnel Power", Range(0.5, 8.0)) = 3.2
        _FresnelMin ("Fresnel Minimum", Range(0.0, 0.6)) = 0.16
        _SkyReflectTint ("Fallback Sky Reflect Tint", Color) = (0.58, 0.68, 0.72, 1)

        [Header(Toon Specular TA 02)]
        [Toggle] _PA_UseSpecularRampTex ("Use Specular Ramp LUT", Float) = 1
        [NoScaleOffset] _PA_SpecularRamp ("Specular Ramp LUT", 2D) = "white" {}
        _SpecColor ("Specular Color", Color) = (0.94, 0.97, 1.0, 1)
        _SpecStrength ("Specular Strength", Range(0.0, 2.0)) = 0.72
        _SpecExponent ("Specular Exponent", Range(8.0, 256.0)) = 96.0
        _SpecThreshold ("Specular Threshold", Range(0.3, 0.98)) = 0.78
        _SpecSoftness ("Specular Softness", Range(0.005, 0.25)) = 0.05
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
        }

        Pass
        {
            Name "PA_Water_Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex WaterVert
            #pragma fragment WaterFrag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            #include "../04_HLSL_Modules/01_Shared_Core/PA_Common.hlsl"
            #include "../04_HLSL_Modules/01_Shared_Core/PA_Normal.hlsl"
            #include "../04_HLSL_Modules/02_Shared_Lighting/PA_LightInput.hlsl"
            #include "../04_HLSL_Modules/02_Shared_Lighting/PA_ToonSpecular.hlsl"
            #include "../04_HLSL_Modules/05_Environment_Only/PA_EnvironmentSurface.hlsl"

            // Global Planar Reflection bound by PA_PlanarReflection.cs
            TEXTURE2D(_PA_PlanarReflectionTex);
            SAMPLER(sampler_PA_PlanarReflectionTex);
            float _PA_HasPlanarReflection;

            TEXTURE2D(_BumpMap);         SAMPLER(sampler_BumpMap);
            TEXTURE2D(_PA_SpecularRamp); SAMPLER(sampler_PA_SpecularRamp);

            CBUFFER_START(UnityPerMaterial)
                float4 _BumpMap_ST;
                float4 _ShallowColor;
                float4 _DeepColor;
                float  _DepthAbsorption;
                float  _EdgeAlphaFade;
                float  _MinOpacity;
                float  _MaxOpacity;

                float  _BumpScale;
                float4 _WaterFlowSpeed;
                float  _RefractionStrength;

                float4 _FoamColor;
                float  _FoamDepth;
                float  _FoamNoiseScale;
                float  _FoamCutoff;
                float  _FoamRippleFreq;
                float  _FoamRippleSpeed;
                float  _FoamOpacity;

                float  _ReflectionStrength;
                float  _PlanarReflectDistort;
                float  _FresnelPower;
                float  _FresnelMin;
                float4 _SkyReflectTint;

                float  _PA_UseSpecularRampTex;
                float4 _SpecColor;
                float  _SpecStrength;
                float  _SpecExponent;
                float  _SpecThreshold;
                float  _SpecSoftness;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float4 tangentOS  : TANGENT;
                float2 uv0        : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS  : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                float3 normalWS    : TEXCOORD1;
                float4 tangentWS   : TEXCOORD2;
                float2 uv0         : TEXCOORD3;
                float4 shadowCoord : TEXCOORD4;
                float  fogFactor   : TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings WaterVert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);

                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs   nrmInputs = GetVertexNormalInputs(input.normalOS, input.tangentOS);

                o.positionCS  = posInputs.positionCS;
                o.positionWS  = posInputs.positionWS;
                o.normalWS    = nrmInputs.normalWS;
                o.tangentWS   = float4(nrmInputs.tangentWS, input.tangentOS.w);
                o.uv0         = TRANSFORM_TEX(input.uv0, _BumpMap);
                o.shadowCoord = GetShadowCoord(posInputs);
                o.fogFactor   = ComputeFogFactor(posInputs.positionCS.z);
                return o;
            }

            half4 WaterFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);

                // 1. Dual-scrolling ripple normal (reuses PA_SampleWaterDualNormalTS)
                float3 nWS_raw = PA_SafeNormalize(input.normalWS, float3(0.0, 1.0, 0.0));
                float3 tWS_raw = PA_SafeNormalize(input.tangentWS.xyz, float3(1.0, 0.0, 0.0));
                float3 bWS_raw = PA_SafeNormalize(cross(nWS_raw, tWS_raw) * input.tangentWS.w, float3(0.0, 0.0, 1.0));
                float3 normalTS = PA_SampleWaterDualNormalTS(
                    TEXTURE2D_ARGS(_BumpMap, sampler_BumpMap),
                    input.uv0,
                    _BumpScale,
                    _WaterFlowSpeed);
                float3 normalWS = PA_ResolveNormalWS(nWS_raw, tWS_raw, bWS_raw, 1.0, normalTS);
                float3 viewDirWS = PA_SafeNormalize(GetWorldSpaceNormalizeViewDir(input.positionWS), float3(0.0, 1.0, 0.0));

                // 2. Depth calculation (View Eye Depth difference for underwater bed & emergent rocks)
                float rawSceneDepth = SampleSceneDepth(screenUV);
                float sceneEyeDepth = LinearEyeDepth(rawSceneDepth, _ZBufferParams);
                float surfEyeDepth  = LinearEyeDepth(input.positionCS.z, _ZBufferParams);
                float rawWaterDepth = max(0.0, sceneEyeDepth - surfEyeDepth);

                // 3. Depth-safe Screen-Space Refraction (prevents emergent rocks from bleeding into water)
                float2 refractOffset = normalTS.xy * _RefractionStrength * saturate(rawWaterDepth * 3.0);
                float2 refractedUV = saturate(screenUV + refractOffset);
                float refractedDepth = LinearEyeDepth(SampleSceneDepth(refractedUV), _ZBufferParams) - surfEyeDepth;
                if (refractedDepth < 0.0)
                {
                    refractedUV = screenUV;
                    refractedDepth = rawWaterDepth;
                }
                float3 underWaterRGB = SampleSceneColor(refractedUV);

                // 4. Beer-Lambert Depth Absorption & Shallow-to-Deep Color
                float depthT = 1.0 - exp(-refractedDepth * _DepthAbsorption);
                float3 waterTint = lerp(_ShallowColor.rgb, _DeepColor.rgb, depthT);
                float waterBodyOpacity = lerp(_MinOpacity, _MaxOpacity, depthT);
                float3 refractedBody = lerp(underWaterRGB * lerp(float3(1.0, 1.0, 1.0), waterTint * 1.8, 0.55), waterTint, waterBodyOpacity);

                // 5. Planar Reflection (mirrored real-time creek reflection) + Fallback Probe/Sky
                float ndotv = saturate(dot(normalWS, viewDirWS));
                float fresnel = lerp(_FresnelMin, 1.0, pow(1.0 - ndotv, max(0.5, _FresnelPower)));

                float3 reflRGB;
                if (_PA_HasPlanarReflection > 0.5)
                {
                    float2 planarUV = saturate(screenUV + normalTS.xy * _PlanarReflectDistort);
                    reflRGB = SAMPLE_TEXTURE2D(_PA_PlanarReflectionTex, sampler_PA_PlanarReflectionTex, planarUV).rgb;
                }
                else
                {
                    float3 reflDir = reflect(-viewDirWS, normalWS);
                    #if defined(_FORWARD_PLUS)
                        float3 probeRefl = GlossyEnvironmentReflection(reflDir, input.positionWS, 0.08, 1.0, screenUV);
                    #else
                        float3 probeRefl = GlossyEnvironmentReflection(reflDir, 0.08, 1.0);
                    #endif
                    reflRGB = lerp(probeRefl, _SkyReflectTint.rgb, 0.35);
                }

                // 6. Primary Light & Stylized Toon Specular (reuses PA_GetPrimaryLight & PA_EvaluateToonSpecular)
                PA_LightData mainLD = PA_GetPrimaryLight(
                    input.positionWS,
                    input.shadowCoord,
                    1.0,
                    0.0,
                    float3(0.0, 1.0, 0.0),
                    float3(1.0, 1.0, 1.0));

                PA_RegionSpecParams specP;
                specP.strength  = _SpecStrength;
                specP.exponent  = _SpecExponent;
                specP.threshold = _SpecThreshold;
                specP.color     = _SpecColor.rgb;

                float3 specRGB = PA_EvaluateToonSpecular(
                    normalWS,
                    mainLD.directionWS,
                    viewDirWS,
                    mainLD.color,
                    mainLD.distanceAtten * mainLD.shadowAtten,
                    1.0,
                    0.0,
                    0.0,
                    specP,
                    _SpecSoftness,
                    _PA_UseSpecularRampTex,
                    TEXTURE2D_ARGS(_PA_SpecularRamp, sampler_PA_SpecularRamp));

                // Subtle shadow darkening on water body
                float waterLit = lerp(0.68, 1.0, mainLD.shadowAtten);
                float3 surfaceRGB = lerp(refractedBody * waterLit, reflRGB, saturate(fresnel * _ReflectionStrength)) + specRGB;

                // 7. Stylized Rock & Shoreline Foam Ring
                float foamBand = 1.0 - saturate(rawWaterDepth / max(0.005, _FoamDepth));
                float3 foamPos = input.positionWS * _FoamNoiseScale + float3(_Time.y * 0.18, 0.0, _Time.y * 0.35);
                float foamNoise = PA_EnvValueNoise3D(foamPos) * 0.65 + PA_EnvValueNoise3D(foamPos * 2.15 + 5.7) * 0.35;
                float rippleRing = sin(rawWaterDepth * _FoamRippleFreq - _Time.y * _FoamRippleSpeed) * 0.5 + 0.5;
                float foamSignal = foamBand * (0.58 + 0.42 * foamNoise) + foamBand * foamBand * rippleRing * 0.35;
                float foamMask = smoothstep(_FoamCutoff, _FoamCutoff + 0.12, foamSignal) * _FoamOpacity;

                float3 foamShaded = _FoamColor.rgb * lerp(float3(0.65, 0.72, 0.78), mainLD.color, 0.65);
                surfaceRGB = lerp(surfaceRGB, foamShaded, foamMask);

                // Smooth shoreline alpha fade so stream meets muddy bank without harsh polygon edge
                float edgeAlpha = saturate(rawWaterDepth / max(0.005, _EdgeAlphaFade));
                float finalAlpha = max(edgeAlpha, foamMask * 0.9);

                surfaceRGB = MixFog(surfaceRGB, input.fogFactor);
                return half4(surfaceRGB, finalAlpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
