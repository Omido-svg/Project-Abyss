Shader "Hidden/ProjectAbyss/ScreenStylization"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" }

        Pass
        {
            Name "PA_ScreenStylization"
            ZTest Always
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "../04_HLSL_Modules/01_Shared_Core/PA_Common.hlsl"
            #include "../04_HLSL_Modules/06_Screen_PostProcess/PA_DepthNormalEdge.hlsl"
            #include "../04_HLSL_Modules/06_Screen_PostProcess/PA_DepthRimLight.hlsl"

            TEXTURE2D(_PA_CharBufferTex);
            SAMPLER(sampler_PA_CharBufferTex);
            TEXTURE2D(_PA_CharDepthTex);
            SAMPLER(sampler_PA_CharDepthTex);

            float  _PA_EnableInnerEdge;
            float  _PA_EdgeIntensity;
            float  _PA_EdgeThickness;
            float  _PA_EdgeDepthThreshold;
            float  _PA_EdgeNormalThreshold;
            float4 _PA_EdgeColor;

            float  _PA_EnableDepthRim;
            float  _PA_RimIntensity;
            float  _PA_RimPixelOffset;
            float  _PA_RimDepthThreshold;
            float  _PA_RimWidthScale;
            float4 _PA_RimColor;
            float4 _PA_RimLightDirSS;
            float4 _PA_RimLightDirWS;

            // Screen Debug: 0=Off, 1=CharID, 2=BangsFlag, 3=CharNormal, 4=CharDepth, 5=InnerEdge, 6=DepthRim
            float  _PA_ScreenDebugMode;

            half4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord;
                float4 sceneCol = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
                float2 texelSize = _BlitTexture_TexelSize.xy;

                int sDbg = (int)round(_PA_ScreenDebugMode);
                if (sDbg == 1 || sDbg == 2 || sDbg == 3 || sDbg == 4)
                {
                    float4 cb = SAMPLE_TEXTURE2D(_PA_CharBufferTex, sampler_PA_CharBufferTex, uv);
                    float  cd = SAMPLE_TEXTURE2D(_PA_CharDepthTex,  sampler_PA_CharDepthTex,  uv).r;
                    if (sDbg == 1)
                    {
                        float id = PA_DecodeCharacterID(cb.r);
                        float h = frac(id * 0.38196601);
                        return half4(id > 0.5 ? float3(h, frac(h + 0.33), frac(h + 0.67)) : float3(0,0,0), 1.0);
                    }
                    if (sDbg == 2) return half4(cb.g, cb.g > 0.75 ? 1.0 : 0.0, 0.0, 1.0);
                    if (sDbg == 3) return half4(PA_DecodeOctNormal(cb.ba) * 0.5 + 0.5, 1.0);
                    return half4(saturate(cd * 0.15).xxx, 1.0);
                }

                // TA #09: Interior Depth/Normal Edge (character-only, silhouette suppressed)
                float edgeMask = PA_EvaluateInnerEdge(
                    uv,
                    texelSize,
                    _PA_EdgeThickness,
                    _PA_EdgeDepthThreshold,
                    _PA_EdgeNormalThreshold,
                    _PA_EnableInnerEdge,
                    TEXTURE2D_ARGS(_PA_CharBufferTex, sampler_PA_CharBufferTex),
                    TEXTURE2D_ARGS(_PA_CharDepthTex,  sampler_PA_CharDepthTex));

                // TA #16: Directional Depth Rim Light (character-only, normal-gated, harmonized with surface luminance)
                float rimMask = PA_EvaluateDepthRimLight(
                    uv,
                    texelSize,
                    _PA_RimLightDirSS.xy,
                    _PA_RimLightDirWS.xyz,
                    _PA_RimPixelOffset,
                    _PA_RimDepthThreshold,
                    _PA_RimWidthScale,
                    _PA_EnableDepthRim,
                    TEXTURE2D_ARGS(_PA_CharBufferTex, sampler_PA_CharBufferTex),
                    TEXTURE2D_ARGS(_PA_CharDepthTex,  sampler_PA_CharDepthTex));

                if (sDbg == 5) return half4(edgeMask.xxx, 1.0);
                if (sDbg == 6) return half4(rimMask.xxx, 1.0);

                float3 rgb = sceneCol.rgb;

                // Darken interior crease lines cleanly using scene color tinted by _PA_EdgeColor
                float edgeBlend = saturate(edgeMask * _PA_EdgeIntensity);
                float3 edgeTintCol = rgb * _PA_EdgeColor.rgb;
                rgb = lerp(rgb, edgeTintCol, edgeBlend);

                // Harmonize rim with dark hair/clothing so dark strands get a subtle sleek rim instead of stark chalk-white
                float rimBlend = saturate(rimMask * _PA_RimIntensity) * (1.0 - edgeBlend * 0.75);
                float3 harmonizedRim = _PA_RimColor.rgb * lerp(float3(0.45, 0.48, 0.56), saturate(rgb * 1.4 + 0.35), 0.55);
                rgb += harmonizedRim * rimBlend;

                return half4(rgb, sceneCol.a);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
