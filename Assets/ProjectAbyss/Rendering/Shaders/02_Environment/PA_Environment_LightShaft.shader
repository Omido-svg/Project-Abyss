Shader "ProjectAbyss/Toon/LightShaft"
{
    Properties
    {
        [HDR] _ShaftColor ("Light Shaft Color (HDR)", Color) = (1.0, 0.88, 0.64, 1)
        _Intensity ("Shaft Intensity", Range(0.0, 2.5)) = 0.28
        _FresnelFade ("Edge View-Angle Softness", Range(0.5, 6.0)) = 2.2
        _TopFade ("Top Fade Length", Range(0.01, 0.6)) = 0.16
        _BottomFade ("Bottom Fade Length", Range(0.05, 0.8)) = 0.35
        _DepthFadeDistance ("Floor/Object Depth Fade (m)", Range(0.1, 8.0)) = 1.6
        _CameraNearFade ("Camera Near Fade (m)", Range(0.5, 8.0)) = 2.0

        [Header(Illuminated Dust Motes)]
        _DustScale ("Dust Noise Scale", Range(0.1, 6.0)) = 0.85
        _DustSpeed ("Dust Drift Speed (XYZ)", Vector) = (0.04, -0.07, 0.03, 0)
        _DustContrast ("Dust Modulation Strength", Range(0.0, 1.0)) = 0.42
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+20"
        }

        Pass
        {
            Name "PA_LightShaft"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha One
            ZWrite Off
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex ShaftVert
            #pragma fragment ShaftFrag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "../04_HLSL_Modules/01_Shared_Core/PA_Common.hlsl"
            #include "../04_HLSL_Modules/05_Environment_Only/PA_EnvironmentSurface.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _ShaftColor;
                float  _Intensity;
                float  _FresnelFade;
                float  _TopFade;
                float  _BottomFade;
                float  _DepthFadeDistance;
                float  _CameraNearFade;
                float  _DustScale;
                float4 _DustSpeed;
                float  _DustContrast;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv0        : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float2 uv0        : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings ShaftVert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                VertexPositionInputs p = GetVertexPositionInputs(input.positionOS.xyz);
                o.positionCS = p.positionCS;
                o.positionWS = p.positionWS;
                o.normalWS   = TransformObjectToWorldNormal(input.normalOS);
                o.uv0        = input.uv0;
                return o;
            }

            half4 ShaftFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                float2 screenUV = GetNormalizedScreenSpaceUV(input.positionCS);
                float sceneDepth = LinearEyeDepth(SampleSceneDepth(screenUV), _ZBufferParams);
                float surfDepth  = LinearEyeDepth(input.positionCS.z, _ZBufferParams);
                float depthFade  = saturate(max(0.0, sceneDepth - surfDepth) / max(0.05, _DepthFadeDistance));
                float nearFade   = saturate((surfDepth - 0.35) / max(0.35, _CameraNearFade));

                // Soft cone silhouette via view-normal alignment (zero hard geometric edges!)
                float3 nWS = PA_SafeNormalize(input.normalWS, float3(0, 1, 0));
                float3 vWS = PA_SafeNormalize(GetWorldSpaceNormalizeViewDir(input.positionWS), float3(0, 0, 1));
                float edgeSoft = pow(saturate(abs(dot(nWS, vWS))), max(0.5, _FresnelFade));

                // uv0.y: 1 = top (skylight), 0 = bottom (floor)
                float topAtten = 1.0 - smoothstep(1.0 - _TopFade, 1.0, input.uv0.y);
                float botAtten = smoothstep(0.0, _BottomFade, input.uv0.y);
                float axialFalloff = topAtten * botAtten * lerp(0.45, 1.0, input.uv0.y);

                // Subtle floating dust / light streak modulation
                float3 dp = input.positionWS * _DustScale + _Time.y * _DustSpeed.xyz;
                float dust = PA_EnvValueNoise3D(dp) * 0.65 + PA_EnvValueNoise3D(dp * 2.3 + 7.1) * 0.35;
                float dustMod = lerp(1.0, 0.55 + 0.9 * dust, _DustContrast);

                float alpha = saturate(_Intensity * edgeSoft * axialFalloff * depthFade * nearFade * dustMod);
                return half4(_ShaftColor.rgb, alpha);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
