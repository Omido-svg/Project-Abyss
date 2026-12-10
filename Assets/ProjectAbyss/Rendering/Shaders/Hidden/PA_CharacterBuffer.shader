Shader "Hidden/ProjectAbyss/CharacterBuffer"
{
    // Minimal 2-MRT Companion Shader used by PA_CharacterBufferFeature for Shader Graph Materials.
    // Exception documented in PA_TA_Graph_Exceptions.md: Unity 6 Shader Graph does not support
    // custom multi-render-target output (SV_Target0 RGBA8 + SV_Target1 R32F LinearEyeDepth).
    Properties
    {
        _BaseMap ("Base Map", 2D) = "white" {}
        _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        _AlphaClip ("Alpha Clip", Float) = 0
        _Cutoff ("Cutoff", Range(0, 1)) = 0.5
        _PA_MaterialRole ("Material Role", Float) = 0
        _PA_HasBangsMask ("Has Bangs Mask", Float) = 0
        _PA_HairBangsMask ("Hair Bangs Mask", 2D) = "black" {}
        _FaceCharacterMask ("Face Character Mask", 2D) = "red" {}
        _PA_CharacterID ("Character Render ID", Float) = 1
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" }

        Pass
        {
            Name "PA_CharacterBuffer_Companion"
            Cull Back
            ZWrite Off
            ZTest LEqual

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "../HLSL/Core/PA_Common.hlsl"

            TEXTURE2D(_BaseMap);           SAMPLER(sampler_BaseMap);
            TEXTURE2D(_PA_HairBangsMask);  SAMPLER(sampler_PA_HairBangsMask);
            TEXTURE2D(_FaceCharacterMask); SAMPLER(sampler_FaceCharacterMask);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _BaseColor;
                float  _AlphaClip;
                float  _Cutoff;
                float  _PA_MaterialRole;
                float  _PA_HasBangsMask;
                float  _PA_CharacterID;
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
                float3 normalWS   : TEXCOORD0;
                float2 uv0        : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct MRTOutput
            {
                half4 idNormal : SV_Target0;
                float depthEye : SV_Target1;
            };

            Varyings Vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.normalWS   = TransformObjectToWorldNormal(input.normalOS);
                o.uv0        = TRANSFORM_TEX(input.uv0, _BaseMap);
                return o;
            }

            MRTOutput Frag(Varyings input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                if (_AlphaClip > 0.5)
                {
                    float alpha = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv0).a * _BaseColor.a;
                    clip(alpha - _Cutoff);
                }

                int role = (int)round(_PA_MaterialRole);
                float flags = 0.25;
                if (role == PA_ROLE_HAIR && _PA_HasBangsMask > 0.5)
                {
                    float bangsMask = SAMPLE_TEXTURE2D(_PA_HairBangsMask, sampler_PA_HairBangsMask, input.uv0).r;
                    flags = (bangsMask > 0.45) ? 1.0 : 0.25;
                }
                else if (role == PA_ROLE_FACE)
                {
                    float faceMask = SAMPLE_TEXTURE2D(_FaceCharacterMask, sampler_FaceCharacterMask, input.uv0).a;
                    flags = (faceMask > 0.15) ? 0.50 : 0.25;
                }

                MRTOutput outData;
                float2 octN = PA_EncodeOctNormal(input.normalWS);
                outData.idNormal = half4(PA_EncodeCharacterID(_PA_CharacterID), flags, octN.x, octN.y);
                outData.depthEye = LinearEyeDepth(input.positionCS.z, _ZBufferParams);
                return outData;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
