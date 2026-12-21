Shader "ProjectAbyss/Toon/VolumetricMist"
{
    Properties
    {
        _MistColor ("Mist Color", Color) = (0.52, 0.62, 0.63, 1)
        _ScatterColor ("Sun Scatter Tint", Color) = (0.85, 0.92, 0.90, 1)
        _Opacity ("Overall Opacity", Range(0.0, 1.0)) = 0.24
        _DepthFadeDistance ("Soft Intersection Fade (m)", Range(0.1, 20.0)) = 4.5
        _EdgeFade ("Edge Radial/Box Softness", Range(0.05, 0.5)) = 0.32
        _NoiseScale ("3D Mist Noise Scale", Vector) = (0.08, 0.14, 0.08, 0)
        _NoiseSpeed ("3D Mist Drift Speed", Vector) = (0.03, 0.008, 0.02, 0)
        _NoiseContrast ("Mist Wisp Contrast", Range(0.0, 1.0)) = 0.55
        _ScatterPower ("Forward Scatter Power", Range(1.0, 12.0)) = 3.5
        _ScatterStrength ("Forward Scatter Strength", Range(0.0, 1.5)) = 0.35
        _CameraNearFade ("Camera Near Fade (m)", Range(0.5, 15.0)) = 3.5
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+10"
        }

        Pass
        {
            Name "PA_VolumetricMist"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex MistVert
            #pragma fragment MistFrag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "../04_HLSL_Modules/01_Shared_Core/PA_Common.hlsl"
            #include "../04_HLSL_Modules/05_Environment_Only/PA_EnvironmentSurface.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _MistColor;
                float4 _ScatterColor;
                float  _Opacity;
                float  _DepthFadeDistance;
                float  _EdgeFade;
                float4 _NoiseScale;
                float4 _NoiseSpeed;
                float  _NoiseContrast;
                float  _ScatterPower;
                float  _ScatterStrength;
                float  _CameraNearFade;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv0        : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 uv0        : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings MistVert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                VertexPositionInputs p = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.uv0 = input.uv0;
                return o;
            }

            half4 MistFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
                float sceneDepth = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams);
                float surfDepth  = LinearEyeDepth(input.positionCS.z, _ZBufferParams);
                float depthDiff  = max(0.0, sceneDepth - surfDepth);
                float depthFade  = saturate(depthDiff / max(0.05, _DepthFadeDistance));
                float nearFade   = saturate((surfDepth - 0.5) / max(0.5, _CameraNearFade));

                // Smooth elliptical / quad edge feathering so mist sheets never show hard borders
                float2 centered = input.uv0 * 2.0 - 1.0;
                float dist = length(centered);
                float edgeMask = 1.0 - smoothstep(max(0.01, 1.0 - _EdgeFade * 2.0), 1.0, dist);
                // Vertical softness (denser near bottom, wisps rising at top)
                float vertMask = smoothstep(0.0, 0.25, input.uv0.y) * (1.0 - smoothstep(0.55, 1.0, input.uv0.y));

                // Animated 3D world-space FBM mist wisps
                float3 p = input.positionWS * _NoiseScale.xyz + _Time.y * _NoiseSpeed.xyz;
                float n = PA_EnvValueNoise3D(p) * 0.65 + PA_EnvValueNoise3D(p * 2.17 + 11.3) * 0.35;
                float wisp = lerp(1.0, smoothstep(0.22, 0.82, n), _NoiseContrast);

                // Forward Mie-like scattering toward Main Light
                Light mainLight = GetMainLight();
                float3 viewDir = PA_SafeNormalize(GetWorldSpaceNormalizeViewDir(input.positionWS), float3(0, 0, 1));
                float scatter = pow(saturate(dot(-viewDir, mainLight.direction)), _ScatterPower) * _ScatterStrength;
                float3 finalCol = _MistColor.rgb + _ScatterColor.rgb * scatter;

                float alpha = saturate(_Opacity * edgeMask * lerp(1.0, vertMask, 0.5) * wisp * depthFade * nearFade);
                return half4(finalCol, alpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
